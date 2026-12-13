#Requires -Version 7.0
[CmdletBinding()]
param(
    [string] $DeploymentName = 'load-test-harness',

    [string] $ResourceGroupName,

    [switch] $Force
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$InformationPreference = 'Continue'

Import-Module (Join-Path $PSScriptRoot 'AzureCli.psm1') -Force

function Resolve-ResourceGroupName {
    [OutputType([string])]
    param(
        [Parameter(Mandatory)] [string] $DeploymentName,
        [string] $ResourceGroupName
    )

    if (-not [string]::IsNullOrWhiteSpace($ResourceGroupName)) {
        return $ResourceGroupName
    }

    return (Get-DeploymentOutput -DeploymentName $DeploymentName).resourceGroupName
}

function Test-ResourceGroupExist {
    [OutputType([bool])]
    param([Parameter(Mandatory)] [string] $ResourceGroupName)

    $exists = Invoke-AzCli -Arguments @('group', 'exists', '--name', $ResourceGroupName)

    return $exists.Trim() -eq 'true'
}

function Get-ResourceGroupResource {
    param([Parameter(Mandatory)] [string] $ResourceGroupName)

    return @(Invoke-AzCliJson -Arguments @(
            'resource', 'list',
            '--resource-group', $ResourceGroupName,
            '--query', '[].{name:name,type:type}'
        ))
}

function Write-DeletionPlan {
    param(
        [Parameter(Mandatory)] [string] $ResourceGroupName,
        [Parameter(Mandatory)] [AllowEmptyCollection()] [object[]] $Resources
    )

    Write-Information -MessageData "Resource group $ResourceGroupName contains $($Resources.Count) resources:"
    foreach ($resource in $Resources | Sort-Object -Property type, name) {
        Write-Information -MessageData "  $($resource.name) ($($resource.type))"
    }
}

function Confirm-ResourceGroupDeletion {
    [OutputType([bool])]
    param([Parameter(Mandatory)] [string] $ResourceGroupName)

    $answer = Read-Host -Prompt "Type the resource group name ($ResourceGroupName) to delete it and everything in it, or press Enter to cancel"

    return $answer.Trim() -eq $ResourceGroupName
}

function Invoke-ResourceGroupDeletion {
    param([Parameter(Mandatory)] [string] $ResourceGroupName)

    Write-Information -MessageData "Deleting resource group $ResourceGroupName. This usually takes several minutes."
    Invoke-AzCli -Arguments @('group', 'delete', '--name', $ResourceGroupName, '--yes', '--output', 'none') | Out-Null
    Write-Information -MessageData "Deleted resource group $ResourceGroupName."
}

function Invoke-DeploymentRecordDeletion {
    param([Parameter(Mandatory)] [string] $DeploymentName)

    $deploymentNames = @(Invoke-AzCliJson -Arguments @(
            'deployment', 'sub', 'list',
            '--query', '[].name'
        ))
    if ($deploymentNames -notcontains $DeploymentName) {
        return
    }

    Write-Information -MessageData "Deleting subscription deployment record $DeploymentName so other scripts stop reading its outputs."
    Invoke-AzCli -Arguments @('deployment', 'sub', 'delete', '--name', $DeploymentName) | Out-Null
}

function Write-KeyVaultRetentionNotice {
    param([Parameter(Mandatory)] [AllowEmptyCollection()] [object[]] $Resources)

    $keyVaultNames = @($Resources | Where-Object { $_.type -eq 'Microsoft.KeyVault/vaults' } | ForEach-Object { $_.name })
    foreach ($keyVaultName in $keyVaultNames) {
        Write-Warning ("Key Vault $keyVaultName is now soft-deleted and, because purge protection is on, stays reserved " +
            'for its retention period (90 days). Deploying again with the same prefix and environment fails until ' +
            "you change prefix or environmentName in infra/main.bicepparam, or recreate the resource group and run " +
            "'az keyvault recover --name $keyVaultName'. See the Teardown section of README.md.")
    }
}

Assert-AzCliSignedIn
$usesDeploymentRecord = [string]::IsNullOrWhiteSpace($ResourceGroupName)
$resolvedResourceGroupName = Resolve-ResourceGroupName -DeploymentName $DeploymentName -ResourceGroupName $ResourceGroupName

$resources = @()
if (Test-ResourceGroupExist -ResourceGroupName $resolvedResourceGroupName) {
    $resources = Get-ResourceGroupResource -ResourceGroupName $resolvedResourceGroupName
    Write-DeletionPlan -ResourceGroupName $resolvedResourceGroupName -Resources $resources
    if (-not $Force -and -not (Confirm-ResourceGroupDeletion -ResourceGroupName $resolvedResourceGroupName)) {
        Write-Information -MessageData "Cancelled. Resource group $resolvedResourceGroupName was not deleted."
        return
    }

    Invoke-ResourceGroupDeletion -ResourceGroupName $resolvedResourceGroupName
}
else {
    Write-Information -MessageData "Resource group $resolvedResourceGroupName does not exist; nothing to delete."
}

if ($usesDeploymentRecord) {
    Invoke-DeploymentRecordDeletion -DeploymentName $DeploymentName
}

Write-KeyVaultRetentionNotice -Resources $resources
