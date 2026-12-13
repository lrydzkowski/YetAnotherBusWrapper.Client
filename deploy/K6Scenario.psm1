Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$InformationPreference = 'Continue'

Import-Module (Join-Path $PSScriptRoot 'AzureCli.psm1')

$script:K6Directory = (Resolve-Path -LiteralPath (Join-Path -Path $PSScriptRoot -ChildPath '..' -AdditionalChildPath 'k6')).Path

function Get-K6Directory {
    [CmdletBinding()]
    [OutputType([string])]
    param()

    return $script:K6Directory
}

function Get-K6ScenarioScript {
    [CmdletBinding()]
    [OutputType([string])]
    param([Parameter(Mandatory)] [string] $Scenario)

    $scriptPath = Join-Path -Path $script:K6Directory -ChildPath 'src' -AdditionalChildPath "$Scenario.ts"
    if (-not (Test-Path -LiteralPath $scriptPath -PathType Leaf)) {
        $available = @(Get-ChildItem -LiteralPath (Join-Path $script:K6Directory 'src') -Filter '*.ts' -File |
                Where-Object { $_.BaseName -match '^\d{2}-' } |
                ForEach-Object { $_.BaseName }) -join ', '
        throw "k6 scenario '$Scenario' not found at $scriptPath. Available scenarios: $available."
    }

    return $scriptPath
}

function Initialize-K6ScenarioConfig {
    [CmdletBinding()]
    [OutputType([string])]
    param([Parameter(Mandatory)] [string] $Scenario)

    $configPath = Join-Path -Path $script:K6Directory -ChildPath 'config' -AdditionalChildPath "$Scenario.json"
    if (Test-Path -LiteralPath $configPath -PathType Leaf) {
        Write-Information -MessageData "Scenario configuration: $configPath"
        return $configPath
    }

    $samplePath = "$($configPath)_sample"
    if (-not (Test-Path -LiteralPath $samplePath -PathType Leaf)) {
        throw "Scenario configuration $configPath is missing and there is no sample at $samplePath."
    }

    Copy-Item -LiteralPath $samplePath -Destination $configPath
    Write-Information -MessageData "Created scenario configuration $configPath from $samplePath"

    return $configPath
}

function Get-SenderApiKey {
    [CmdletBinding()]
    [OutputType([string])]
    param(
        [Parameter(Mandatory)] [string] $KeyVaultName,
        [Parameter(Mandatory)] [string] $SecretName
    )

    Write-Information -MessageData "Reading secret $SecretName from Key Vault $KeyVaultName"
    $apiKey = Invoke-AzCli -Arguments @(
        'keyvault', 'secret', 'show',
        '--vault-name', $KeyVaultName,
        '--name', $SecretName,
        '--query', 'value',
        '--output', 'tsv'
    )
    if ([string]::IsNullOrWhiteSpace($apiKey)) {
        throw "Secret $SecretName in Key Vault $KeyVaultName is empty. Run deploy-apps.ps1 first."
    }

    return $apiKey.Trim()
}

function Get-K6RunName {
    [CmdletBinding()]
    [OutputType([string])]
    param([Parameter(Mandatory)] [string] $Scenario)

    return "$Scenario-$([DateTimeOffset]::Now.ToString('yyyyMMdd-HHmmss'))"
}

function Get-K6ResultFileName {
    [CmdletBinding()]
    param([Parameter(Mandatory)] [string] $RunName)

    return [pscustomobject]@{
        Dashboard = "$RunName-dashboard.html"
        Summary = "$RunName-summary.json"
    }
}

Export-ModuleMember -Function Get-K6Directory, Get-K6ScenarioScript, Initialize-K6ScenarioConfig, Get-SenderApiKey, Get-K6RunName, Get-K6ResultFileName
