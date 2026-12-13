#Requires -Version 7.0
[CmdletBinding()]
param(
    [string] $Scenario = '01-smoke',

    [string] $DeploymentName = 'load-test-harness',

    [string] $K6Path = 'k6'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$InformationPreference = 'Continue'

Import-Module (Join-Path $PSScriptRoot 'AzureCli.psm1') -Force
Import-Module (Join-Path $PSScriptRoot 'K6Scenario.psm1') -Force

$script:K6Directory = Get-K6Directory
$script:HostNameVariable = 'SENDER_API_HOST_NAME'
$script:ApiKeyVariable = 'SENDER_API_KEY'
$script:SummaryPathVariable = 'K6_SUMMARY_JSON_PATH'
$script:DashboardVariable = 'K6_WEB_DASHBOARD'
$script:DashboardExportVariable = 'K6_WEB_DASHBOARD_EXPORT'
$script:MinimumK6Version = [version]'2.4.0'

function Assert-K6Installed {
    param([Parameter(Mandatory)] [string] $K6Path)

    if (-not (Get-Command $K6Path -ErrorAction SilentlyContinue)) {
        throw "k6 ('$K6Path') is not installed or not on PATH. Install k6 or pass -K6Path."
    }

    $versionOutput = (& $K6Path version) -join ' '
    if ($LASTEXITCODE -ne 0) {
        throw "'$K6Path version' failed with exit code $LASTEXITCODE."
    }

    if ($versionOutput -notmatch 'v(\d+\.\d+\.\d+)') {
        throw "Could not read the k6 version from '$versionOutput'."
    }

    $version = [version]$Matches[1]
    if ($version -lt $script:MinimumK6Version) {
        throw "k6 $version is older than $($script:MinimumK6Version), the version these scenarios were verified with (native TypeScript and import.meta.resolve). Upgrade k6."
    }

    Write-Information -MessageData "k6: $versionOutput"
}

function Get-ResultPath {
    param([Parameter(Mandatory)] [string] $Scenario)

    $fileName = Get-K6ResultFileName -RunName (Get-K6RunName -Scenario $Scenario)

    return [pscustomobject]@{
        Dashboard = "results/$($fileName.Dashboard)"
        Summary = "results/$($fileName.Summary)"
    }
}

function Invoke-K6Scenario {
    [OutputType([int])]
    param(
        [Parameter(Mandatory)] [string] $K6Path,
        [Parameter(Mandatory)] [string] $ScriptPath,
        [Parameter(Mandatory)] [hashtable] $Environment
    )

    $previousValues = @{}
    foreach ($name in $Environment.Keys) {
        $previousValues[$name] = [Environment]::GetEnvironmentVariable($name)
        [Environment]::SetEnvironmentVariable($name, $Environment[$name])
    }

    Push-Location -LiteralPath $script:K6Directory
    try {
        Write-Information -MessageData "Running k6 scenario $ScriptPath"
        & $K6Path run $ScriptPath | Out-Host
        $exitCode = $LASTEXITCODE
    }
    finally {
        Pop-Location
        foreach ($name in $previousValues.Keys) {
            [Environment]::SetEnvironmentVariable($name, $previousValues[$name])
        }
    }

    return $exitCode
}

function Show-ResultFile {
    param(
        [Parameter(Mandatory)] [string] $Label,
        [Parameter(Mandatory)] [string] $RelativePath
    )

    $path = Join-Path $script:K6Directory $RelativePath
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        Write-Warning "$Label was not written to $path."
        return
    }

    Write-Information -MessageData "$($Label): $path"
}

$scriptPath = Get-K6ScenarioScript -Scenario $Scenario
Assert-K6Installed -K6Path $K6Path
Initialize-K6ScenarioConfig -Scenario $Scenario | Out-Null

Assert-AzCliSignedIn
$outputs = Get-DeploymentOutput -DeploymentName $DeploymentName
Write-Information -MessageData "Sender API: $($outputs.senderApiName) ($($outputs.senderApiHostName))"
$apiKey = Get-SenderApiKey -KeyVaultName $outputs.keyVaultName -SecretName $outputs.apiKeySecretName

$resultPath = Get-ResultPath -Scenario $Scenario
$exitCode = Invoke-K6Scenario -K6Path $K6Path -ScriptPath $scriptPath -Environment @{
    $script:HostNameVariable = $outputs.senderApiHostName
    $script:ApiKeyVariable = $apiKey
    $script:SummaryPathVariable = $resultPath.Summary
    $script:DashboardVariable = 'true'
    $script:DashboardExportVariable = $resultPath.Dashboard
}

Show-ResultFile -Label 'Dashboard' -RelativePath $resultPath.Dashboard
Show-ResultFile -Label 'Summary' -RelativePath $resultPath.Summary
if ($exitCode -ne 0) {
    throw "k6 run of $scriptPath failed with exit code $exitCode (99 means a threshold was crossed)."
}
