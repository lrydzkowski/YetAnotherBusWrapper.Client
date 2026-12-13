#Requires -Version 7.0
[CmdletBinding()]
param(
    [string] $ClientIpAddress,

    [string] $ParameterFile = (Join-Path -Path $PSScriptRoot -ChildPath '..' -AdditionalChildPath 'infra', 'main.bicepparam'),

    [string] $DeploymentName = 'load-test-harness',

    [string] $PublicIpServiceUrl = 'https://api.ipify.org'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$InformationPreference = 'Continue'

Import-Module (Join-Path $PSScriptRoot 'AzureCli.psm1') -Force

$script:DotNetRuntime = 'DOTNETCORE|10.0'

function Resolve-ClientIpAddress {
    param(
        [string] $ClientIpAddress,
        [Parameter(Mandatory)] [string] $PublicIpServiceUrl
    )

    if ([string]::IsNullOrWhiteSpace($ClientIpAddress)) {
        Write-Information -MessageData "Detecting public IP address using $PublicIpServiceUrl"
        $ClientIpAddress = (Invoke-RestMethod -Uri $PublicIpServiceUrl -TimeoutSec 30).ToString().Trim()
    }

    $parsedAddress = $null
    $isIpv4 = [System.Net.IPAddress]::TryParse($ClientIpAddress, [ref] $parsedAddress) `
        -and $parsedAddress.AddressFamily -eq [System.Net.Sockets.AddressFamily]::InterNetwork
    if (-not $isIpv4) {
        throw "Client IP address '$ClientIpAddress' is not a valid IPv4 address."
    }

    return $parsedAddress.ToString()
}

function Get-TemplateParameter {
    param([Parameter(Mandatory)] [string] $ParameterFile)

    $buildOutput = Invoke-AzCli -Arguments @('bicep', 'build-params', '--file', $ParameterFile, '--stdout')
    $parametersJson = ($buildOutput | ConvertFrom-Json).parametersJson | ConvertFrom-Json

    $values = @{}
    foreach ($property in $parametersJson.parameters.PSObject.Properties) {
        $values[$property.Name] = $property.Value.value
    }

    return $values
}

function Assert-PlatformAvailability {
    param(
        [Parameter(Mandatory)] [string] $Location,
        [Parameter(Mandatory)] [string] $PlanSku
    )

    $runtimes = @(Invoke-AzCliJson -Arguments @(
            'webapp', 'list-runtimes',
            '--os-type', 'linux',
            '--query', '[].config'
        ))
    if ($runtimes -notcontains $script:DotNetRuntime) {
        throw "App Service on Linux does not list the $($script:DotNetRuntime) runtime."
    }

    Write-Information -MessageData "App Service on Linux supports $($script:DotNetRuntime)."

    $locations = @(Invoke-AzCliJson -Arguments @(
            'appservice', 'list-locations',
            '--sku', $PlanSku.ToUpperInvariant(),
            '--linux-workers-enabled',
            '--query', '[].name'
        ))
    $normalizedLocations = $locations | ForEach-Object { ($_ -replace '\s', '').ToLowerInvariant() }
    if ($normalizedLocations -notcontains $Location.ToLowerInvariant()) {
        throw "App Service plan SKU $PlanSku is not available for Linux in region $Location."
    }

    Write-Information -MessageData "App Service plan SKU $PlanSku is available for Linux in $Location."
}

function Invoke-InfrastructureDeployment {
    param(
        [Parameter(Mandatory)] [string] $DeploymentName,
        [Parameter(Mandatory)] [string] $Location,
        [Parameter(Mandatory)] [string] $ParameterFile
    )

    Write-Information -MessageData "Deploying subscription deployment '$DeploymentName' in $Location with $ParameterFile"
    Invoke-AzCli -Arguments @(
        'deployment', 'sub', 'create',
        '--name', $DeploymentName,
        '--location', $Location,
        '--parameters', $ParameterFile,
        '--output', 'none'
    ) | Out-Null
}

function Write-DeploymentSummary {
    param([Parameter(Mandatory)] [pscustomobject] $Outputs)

    Write-Information -MessageData 'Deployed resources:'
    Write-Information -MessageData ($Outputs | Format-List | Out-String)
}

$resolvedParameterFile = (Resolve-Path -LiteralPath $ParameterFile).Path
Assert-AzCliSignedIn

$previousClientIpAddress = $env:CLIENT_IP_ADDRESS
try {
    $env:CLIENT_IP_ADDRESS = Resolve-ClientIpAddress -ClientIpAddress $ClientIpAddress -PublicIpServiceUrl $PublicIpServiceUrl
    Write-Information -MessageData "Client IP address: $env:CLIENT_IP_ADDRESS"

    $parameters = Get-TemplateParameter -ParameterFile $resolvedParameterFile
    Assert-PlatformAvailability -Location $parameters.location -PlanSku $parameters.appServicePlanSku
    Invoke-InfrastructureDeployment -DeploymentName $DeploymentName -Location $parameters.location -ParameterFile $resolvedParameterFile
    Write-DeploymentSummary -Outputs (Get-DeploymentOutput -DeploymentName $DeploymentName)
}
finally {
    $env:CLIENT_IP_ADDRESS = $previousClientIpAddress
}
