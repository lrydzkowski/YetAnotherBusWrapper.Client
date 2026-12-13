Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$InformationPreference = 'Continue'

function Invoke-AzCli {
    [CmdletBinding()]
    [OutputType([string])]
    param(
        [Parameter(Mandatory)]
        [string[]] $Arguments
    )

    $output = & az @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "Azure CLI command 'az $($Arguments -join ' ')' failed with exit code $LASTEXITCODE."
    }

    return ($output -join [Environment]::NewLine)
}

function Invoke-AzCliJson {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string[]] $Arguments
    )

    $json = Invoke-AzCli -Arguments ($Arguments + @('--output', 'json'))
    if ([string]::IsNullOrWhiteSpace($json)) {
        return $null
    }

    return ($json | ConvertFrom-Json)
}

function Assert-AzCliSignedIn {
    [CmdletBinding()]
    param()

    if (-not (Get-Command az -ErrorAction SilentlyContinue)) {
        throw 'Azure CLI (az) is not installed or not on PATH.'
    }

    $account = Invoke-AzCliJson -Arguments @('account', 'show')
    Write-Information -MessageData "Subscription: $($account.name) ($($account.id))"
}

function Get-DeploymentOutput {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string] $DeploymentName
    )

    $outputs = Invoke-AzCliJson -Arguments @(
        'deployment', 'sub', 'show',
        '--name', $DeploymentName,
        '--query', 'properties.outputs'
    )
    if ($null -eq $outputs) {
        throw "Subscription deployment '$DeploymentName' has no outputs. Run deploy-infra.ps1 first."
    }

    $values = [ordered]@{}
    foreach ($property in $outputs.PSObject.Properties) {
        $values[$property.Name] = $property.Value.value
    }

    return [pscustomobject]$values
}

Export-ModuleMember -Function Invoke-AzCli, Invoke-AzCliJson, Assert-AzCliSignedIn, Get-DeploymentOutput
