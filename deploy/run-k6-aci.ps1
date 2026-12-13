#Requires -Version 7.0
[CmdletBinding()]
param(
    [string] $Scenario = '01-smoke',

    [string] $DeploymentName = 'load-test-harness',

    [string] $K6Image = 'grafana/k6:2.4.0',

    [ValidatePattern('^[a-z0-9]{3,24}$')]
    [string] $StorageAccountName,

    [ValidateRange(1, 4)]
    [int] $Cpu = 2,

    [ValidateRange(1, 16)]
    [int] $MemoryInGb = 4,

    [ValidateRange(1, 1440)]
    [int] $TimeoutMinutes = 180
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$InformationPreference = 'Continue'

Import-Module (Join-Path $PSScriptRoot 'AzureCli.psm1') -Force
Import-Module (Join-Path $PSScriptRoot 'K6Scenario.psm1') -Force

$script:K6Directory = Get-K6Directory
$script:ContainerInstanceNamespace = 'Microsoft.ContainerInstance'
$script:StorageNamespace = 'Microsoft.Storage'
$script:ContainerGroupApiVersion = '2023-05-01'
$script:ContainerName = 'k6'
$script:FileShareName = 'k6-runs'
$script:FileShareQuotaGb = 5
$script:MountPath = '/mnt/k6'
$script:ResultsDirectoryName = 'results'
$script:PollSeconds = 15
$script:MaxStatusFailures = 5
$script:TerminatedState = 'Terminated'
$script:FailedProvisioningState = 'Failed'

function Get-ResourceGroup {
    param([Parameter(Mandatory)] [string] $ResourceGroupName)

    return Invoke-AzCliJson -Arguments @(
        'group', 'show',
        '--name', $ResourceGroupName,
        '--query', '{id:id,location:location}'
    )
}

function Assert-ContainerInstancesAvailable {
    param([Parameter(Mandatory)] [string] $Location)

    $provider = Invoke-AzCliJson -Arguments @('provider', 'show', '--namespace', $script:ContainerInstanceNamespace)
    $containerGroups = @($provider.resourceTypes | Where-Object { $_.resourceType -eq 'containerGroups' })
    if ($containerGroups.Count -eq 0) {
        throw "Resource provider $($script:ContainerInstanceNamespace) does not list the containerGroups resource type."
    }

    $normalizedLocations = @($containerGroups[0].locations | ForEach-Object { ($_ -replace '\s', '').ToLowerInvariant() })
    if ($normalizedLocations -notcontains $Location.ToLowerInvariant()) {
        throw "Azure Container Instances is not available in region $Location."
    }

    Write-Information -MessageData "Azure Container Instances is available in $Location."
    Register-ResourceProvider -Namespace $script:ContainerInstanceNamespace -RegistrationState $provider.registrationState
}

function Initialize-ResourceProvider {
    param([Parameter(Mandatory)] [string] $Namespace)

    $registrationState = Invoke-AzCli -Arguments @(
        'provider', 'show',
        '--namespace', $Namespace,
        '--query', 'registrationState',
        '--output', 'tsv'
    )
    Register-ResourceProvider -Namespace $Namespace -RegistrationState $registrationState.Trim()
}

function Register-ResourceProvider {
    param(
        [Parameter(Mandatory)] [string] $Namespace,
        [Parameter(Mandatory)] [string] $RegistrationState
    )

    if ($RegistrationState -eq 'Registered') {
        return
    }

    Write-Information -MessageData "Registering resource provider $Namespace (state: $RegistrationState)."
    Invoke-AzCli -Arguments @('provider', 'register', '--namespace', $Namespace, '--wait') | Out-Null
}

function Get-AciResourceName {
    param(
        [Parameter(Mandatory)] [pscustomobject] $ResourceGroup,
        [Parameter(Mandatory)] [string] $ResourceGroupName,
        [string] $StorageAccountName
    )

    if ($ResourceGroupName -notmatch '^rg-(?<prefix>[a-z0-9]+)-(?<environment>.+)$') {
        throw "Resource group name '$ResourceGroupName' does not follow rg-<prefix>-<env>, so the container group name cannot be derived."
    }

    $prefix = $Matches.prefix
    $environment = $Matches.environment.ToLowerInvariant()
    if ([string]::IsNullOrWhiteSpace($StorageAccountName)) {
        $StorageAccountName = Get-DefaultStorageAccountName -Prefix $prefix -Environment $environment -ResourceGroupId $ResourceGroup.id
    }

    return [pscustomobject]@{
        ContainerGroup = "ci-$prefix-k6-$environment"
        StorageAccount = $StorageAccountName
    }
}

function Get-DefaultStorageAccountName {
    [OutputType([string])]
    param(
        [Parameter(Mandatory)] [string] $Prefix,
        [Parameter(Mandatory)] [string] $Environment,
        [Parameter(Mandatory)] [string] $ResourceGroupId
    )

    $hashBytes = [System.Security.Cryptography.SHA256]::HashData([System.Text.Encoding]::UTF8.GetBytes($ResourceGroupId.ToLowerInvariant()))
    $suffix = [Convert]::ToHexString($hashBytes).Substring(0, 6).ToLowerInvariant()
    $name = "st$Prefix$($Environment -replace '[^a-z0-9]', '')$suffix"

    return $name.Substring(0, [Math]::Min($name.Length, 24))
}

function Initialize-StorageAccount {
    param(
        [Parameter(Mandatory)] [string] $ResourceGroupName,
        [Parameter(Mandatory)] [string] $Name,
        [Parameter(Mandatory)] [string] $Location
    )

    $existingNames = @(Invoke-AzCliJson -Arguments @(
            'storage', 'account', 'list',
            '--resource-group', $ResourceGroupName,
            '--query', '[].name'
        ))
    if ($existingNames -contains $Name) {
        Write-Information -MessageData "Storage account $Name already exists."
        return
    }

    $nameAvailable = Invoke-AzCli -Arguments @(
        'storage', 'account', 'check-name',
        '--name', $Name,
        '--query', 'nameAvailable',
        '--output', 'tsv'
    )
    if ($nameAvailable.Trim() -ne 'true') {
        throw "Storage account name $Name is taken. Pass another name with -StorageAccountName."
    }

    Write-Information -MessageData "Creating storage account $Name in $ResourceGroupName."
    Invoke-AzCli -Arguments @(
        'storage', 'account', 'create',
        '--name', $Name,
        '--resource-group', $ResourceGroupName,
        '--location', $Location,
        '--sku', 'Standard_LRS',
        '--kind', 'StorageV2',
        '--min-tls-version', 'TLS1_2',
        '--https-only', 'true',
        '--allow-blob-public-access', 'false',
        '--output', 'none'
    ) | Out-Null
}

function Initialize-FileShare {
    param(
        [Parameter(Mandatory)] [string] $ResourceGroupName,
        [Parameter(Mandatory)] [string] $StorageAccountName
    )

    $share = Invoke-AzCliJson -Arguments @(
        'storage', 'share-rm', 'exists',
        '--resource-group', $ResourceGroupName,
        '--storage-account', $StorageAccountName,
        '--name', $script:FileShareName
    )
    if ($share.exists) {
        Write-Information -MessageData "File share $($script:FileShareName) already exists in $StorageAccountName."
        return
    }

    Write-Information -MessageData "Creating file share $($script:FileShareName) in $StorageAccountName."
    Invoke-AzCli -Arguments @(
        'storage', 'share-rm', 'create',
        '--resource-group', $ResourceGroupName,
        '--storage-account', $StorageAccountName,
        '--name', $script:FileShareName,
        '--quota', $script:FileShareQuotaGb,
        '--output', 'none'
    ) | Out-Null
}

function Get-StorageAccountKey {
    [OutputType([string])]
    param(
        [Parameter(Mandatory)] [string] $ResourceGroupName,
        [Parameter(Mandatory)] [string] $StorageAccountName
    )

    $key = Invoke-AzCli -Arguments @(
        'storage', 'account', 'keys', 'list',
        '--resource-group', $ResourceGroupName,
        '--account-name', $StorageAccountName,
        '--query', '[0].value',
        '--output', 'tsv'
    )
    if ([string]::IsNullOrWhiteSpace($key)) {
        throw "Storage account $StorageAccountName returned no access key."
    }

    return $key.Trim()
}

function Invoke-WithStorageCredential {
    param(
        [Parameter(Mandatory)] [string] $StorageAccountName,
        [Parameter(Mandatory)] [string] $StorageAccountKey,
        [Parameter(Mandatory)] [scriptblock] $Action
    )

    $previousAccount = $env:AZURE_STORAGE_ACCOUNT
    $previousKey = $env:AZURE_STORAGE_KEY
    $env:AZURE_STORAGE_ACCOUNT = $StorageAccountName
    $env:AZURE_STORAGE_KEY = $StorageAccountKey
    try {
        return & $Action
    }
    finally {
        $env:AZURE_STORAGE_ACCOUNT = $previousAccount
        $env:AZURE_STORAGE_KEY = $previousKey
    }
}

function Publish-K6File {
    param(
        [Parameter(Mandatory)] [string] $RunName,
        [Parameter(Mandatory)] [string] $ConfigPath
    )

    $stagingDirectory = Join-Path ([System.IO.Path]::GetTempPath()) "k6-aci-$([guid]::NewGuid().ToString('N'))"
    try {
        Copy-K6FileToStaging -StagingDirectory $stagingDirectory -ConfigPath $ConfigPath
        Write-Information -MessageData "Uploading k6 scripts and $ConfigPath to $($script:FileShareName)/$RunName"
        Invoke-AzCli -Arguments @(
            'storage', 'file', 'upload-batch',
            '--destination', $script:FileShareName,
            '--destination-path', $RunName,
            '--source', $stagingDirectory,
            '--output', 'none'
        ) | Out-Null
        Invoke-AzCli -Arguments @(
            'storage', 'directory', 'create',
            '--share-name', $script:FileShareName,
            '--name', "$RunName/$($script:ResultsDirectoryName)",
            '--output', 'none'
        ) | Out-Null
    }
    finally {
        if (Test-Path -LiteralPath $stagingDirectory) {
            Remove-Item -LiteralPath $stagingDirectory -Recurse -Force
        }
    }
}

function Copy-K6FileToStaging {
    param(
        [Parameter(Mandatory)] [string] $StagingDirectory,
        [Parameter(Mandatory)] [string] $ConfigPath
    )

    $configDirectory = Join-Path $StagingDirectory 'config'
    New-Item -ItemType Directory -Path $configDirectory -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $script:K6Directory 'src') -Destination $StagingDirectory -Recurse
    Copy-Item -LiteralPath $ConfigPath -Destination $configDirectory
}

function Get-ContainerResultPath {
    param([Parameter(Mandatory)] [string] $RunName)

    $directory = "$($script:MountPath)/$RunName/$($script:ResultsDirectoryName)"
    $fileName = Get-K6ResultFileName -RunName $RunName

    return [pscustomobject]@{
        Dashboard = "$directory/$($fileName.Dashboard)"
        Summary = "$directory/$($fileName.Summary)"
    }
}

function Get-ContainerGroupDefinition {
    param(
        [Parameter(Mandatory)] [pscustomobject] $Settings,
        [Parameter(Mandatory)] [string] $RunName,
        [Parameter(Mandatory)] [string] $SenderApiHostName,
        [Parameter(Mandatory)] [string] $ApiKey
    )

    $resultPath = Get-ContainerResultPath -RunName $RunName
    $scriptPath = "$($script:MountPath)/$RunName/src/$($Settings.Scenario).ts"

    return [ordered]@{
        apiVersion = $script:ContainerGroupApiVersion
        type = "$($script:ContainerInstanceNamespace)/containerGroups"
        name = $Settings.ContainerGroupName
        location = $Settings.Location
        properties = [ordered]@{
            osType = 'Linux'
            restartPolicy = 'Never'
            subnetIds = @(@{ id = $Settings.SubnetId })
            containers = @(
                [ordered]@{
                    name = $script:ContainerName
                    properties = [ordered]@{
                        image = $Settings.Image
                        command = @('k6', 'run', '--quiet', $scriptPath)
                        resources = @{ requests = [ordered]@{ cpu = $Settings.Cpu; memoryInGB = $Settings.MemoryInGb } }
                        environmentVariables = @(
                            [ordered]@{ name = 'SENDER_API_HOST_NAME'; secureValue = $SenderApiHostName },
                            [ordered]@{ name = 'SENDER_API_KEY'; secureValue = $ApiKey },
                            [ordered]@{ name = 'K6_SUMMARY_JSON_PATH'; value = $resultPath.Summary },
                            [ordered]@{ name = 'K6_WEB_DASHBOARD'; value = 'true' },
                            [ordered]@{ name = 'K6_WEB_DASHBOARD_EXPORT'; value = $resultPath.Dashboard }
                        )
                        volumeMounts = @([ordered]@{ name = $script:FileShareName; mountPath = $script:MountPath })
                    }
                }
            )
            volumes = @(
                [ordered]@{
                    name = $script:FileShareName
                    azureFile = [ordered]@{
                        shareName = $script:FileShareName
                        storageAccountName = $Settings.StorageAccountName
                        storageAccountKey = $Settings.StorageAccountKey
                    }
                }
            )
        }
    }
}

function Assert-ContainerGroupAbsent {
    param(
        [Parameter(Mandatory)] [string] $ResourceGroupName,
        [Parameter(Mandatory)] [string] $ContainerGroupName
    )

    $existingNames = @(Invoke-AzCliJson -Arguments @(
            'container', 'list',
            '--resource-group', $ResourceGroupName,
            '--query', '[].name'
        ))
    if ($existingNames -contains $ContainerGroupName) {
        throw "Container group $ContainerGroupName already exists in $ResourceGroupName. Another run may be in progress; if not, delete it with 'az container delete --resource-group $ResourceGroupName --name $ContainerGroupName --yes'."
    }
}

function Publish-K6ContainerGroup {
    param(
        [Parameter(Mandatory)] [string] $ResourceGroupName,
        [Parameter(Mandatory)] [System.Collections.IDictionary] $Definition
    )

    $definitionFile = Join-Path ([System.IO.Path]::GetTempPath()) "k6-aci-$([guid]::NewGuid().ToString('N')).json"
    try {
        ConvertTo-Json -InputObject $Definition -Depth 10 | Set-Content -LiteralPath $definitionFile -Encoding utf8NoBOM
        Write-Information -MessageData "Creating container group $($Definition.name) from $($Definition.properties.containers[0].properties.image) in $ResourceGroupName"
        Invoke-AzCli -Arguments @(
            'container', 'create',
            '--resource-group', $ResourceGroupName,
            '--file', $definitionFile,
            '--output', 'none'
        ) | Out-Null
    }
    finally {
        if (Test-Path -LiteralPath $definitionFile) {
            Remove-Item -LiteralPath $definitionFile -Force
        }
    }
}

function Wait-ContainerTerminated {
    [OutputType([int])]
    param(
        [Parameter(Mandatory)] [string] $ResourceGroupName,
        [Parameter(Mandatory)] [string] $ContainerGroupName,
        [Parameter(Mandatory)] [int] $TimeoutMinutes
    )

    $deadline = [DateTimeOffset]::UtcNow.AddMinutes($TimeoutMinutes)
    $lastStatus = ''
    $statusFailures = 0
    Write-Information -MessageData "Waiting up to $TimeoutMinutes min for container $($script:ContainerName) in $ContainerGroupName to finish"
    while ([DateTimeOffset]::UtcNow -lt $deadline) {
        try {
            $status = Get-ContainerStatus -ResourceGroupName $ResourceGroupName -ContainerGroupName $ContainerGroupName
        }
        catch {
            $statusFailures++
            if ($statusFailures -ge $script:MaxStatusFailures) {
                throw
            }

            Write-Warning "Reading the status of $ContainerGroupName failed (attempt $statusFailures of $($script:MaxStatusFailures)): $($_.Exception.Message) Retrying in $($script:PollSeconds) s."
            Start-Sleep -Seconds $script:PollSeconds
            continue
        }

        $statusFailures = 0

        $statusText = "provisioning: $($status.provisioningState), container: $($status.state) $($status.detailStatus)".Trim()
        if ($statusText -ne $lastStatus) {
            Write-Information -MessageData "Container group $($ContainerGroupName): $statusText"
            $lastStatus = $statusText
        }

        if ($status.state -eq $script:TerminatedState) {
            if ($null -eq $status.exitCode) {
                throw "Container $($script:ContainerName) in $ContainerGroupName terminated without an exit code ($statusText)."
            }

            return [int]$status.exitCode
        }

        if ($status.provisioningState -eq $script:FailedProvisioningState) {
            throw "Container group $ContainerGroupName failed to provision ($statusText)."
        }

        Start-Sleep -Seconds $script:PollSeconds
    }

    throw "Container $($script:ContainerName) in $ContainerGroupName did not finish within $TimeoutMinutes min (last status: $lastStatus)."
}

function Get-ContainerStatus {
    param(
        [Parameter(Mandatory)] [string] $ResourceGroupName,
        [Parameter(Mandatory)] [string] $ContainerGroupName
    )

    $status = Invoke-AzCliJson -Arguments @(
        'container', 'show',
        '--resource-group', $ResourceGroupName,
        '--name', $ContainerGroupName,
        '--query', '{provisioningState:provisioningState,state:containers[0].instanceView.currentState.state,exitCode:containers[0].instanceView.currentState.exitCode,detailStatus:containers[0].instanceView.currentState.detailStatus}'
    )
    if ($null -eq $status) {
        throw "Azure CLI returned no status for container group $ContainerGroupName."
    }

    return $status
}

function Show-ContainerLog {
    param(
        [Parameter(Mandatory)] [string] $ResourceGroupName,
        [Parameter(Mandatory)] [string] $ContainerGroupName
    )

    $logs = Invoke-AzCli -Arguments @(
        'container', 'logs',
        '--resource-group', $ResourceGroupName,
        '--name', $ContainerGroupName,
        '--container-name', $script:ContainerName
    )
    Write-Information -MessageData "=== Logs of container $($script:ContainerName) in $ContainerGroupName"
    if (-not [string]::IsNullOrWhiteSpace($logs)) {
        Write-Information -MessageData $logs
    }

    Write-Information -MessageData '=== End of logs'
}

function Show-ContainerLogAfterFailure {
    param(
        [Parameter(Mandatory)] [string] $ResourceGroupName,
        [Parameter(Mandatory)] [string] $ContainerGroupName
    )

    try {
        Show-ContainerLog -ResourceGroupName $ResourceGroupName -ContainerGroupName $ContainerGroupName
    }
    catch {
        Write-Warning "Could not read the logs of $($ContainerGroupName): $($_.Exception.Message)"
    }
}

function Save-K6Result {
    param([Parameter(Mandatory)] [string] $RunName)

    $sharePath = "$RunName/$($script:ResultsDirectoryName)"
    $localDirectory = Join-Path $script:K6Directory $script:ResultsDirectoryName
    New-Item -ItemType Directory -Path $localDirectory -Force | Out-Null
    $files = @(Invoke-AzCliJson -Arguments @(
            'storage', 'file', 'list',
            '--share-name', $script:FileShareName,
            '--path', $sharePath,
            '--exclude-dir'
        ))
    if ($files.Count -eq 0) {
        Write-Warning "k6 wrote no result files to $($script:FileShareName)/$sharePath."
        return
    }

    foreach ($file in $files) {
        $destination = Join-Path $localDirectory $file.name
        Invoke-AzCli -Arguments @(
            'storage', 'file', 'download',
            '--share-name', $script:FileShareName,
            '--path', "$sharePath/$($file.name)",
            '--dest', $destination,
            '--output', 'none'
        ) | Out-Null
        Write-Information -MessageData "Downloaded $destination"
    }

    $expectedFileName = Get-K6ResultFileName -RunName $RunName
    foreach ($fileName in @($expectedFileName.Dashboard, $expectedFileName.Summary)) {
        if (@($files.name) -notcontains $fileName) {
            Write-Warning "k6 did not write $fileName (k6 skips the dashboard export for very short runs)."
        }
    }
}

function Unpublish-K6ContainerGroup {
    param(
        [Parameter(Mandatory)] [string] $ResourceGroupName,
        [Parameter(Mandatory)] [string] $ContainerGroupName,
        [switch] $WarnOnFailure
    )

    Write-Information -MessageData "Deleting container group $ContainerGroupName"
    try {
        Invoke-AzCli -Arguments @(
            'container', 'delete',
            '--resource-group', $ResourceGroupName,
            '--name', $ContainerGroupName,
            '--yes',
            '--output', 'none'
        ) | Out-Null
    }
    catch {
        if (-not $WarnOnFailure) {
            throw
        }

        Write-Warning "Deleting container group $ContainerGroupName failed: $($_.Exception.Message) Delete it with 'az container delete --resource-group $ResourceGroupName --name $ContainerGroupName --yes'."
    }
}

function Invoke-K6ContainerRun {
    [OutputType([int])]
    param(
        [Parameter(Mandatory)] [pscustomobject] $Settings,
        [Parameter(Mandatory)] [string] $RunName,
        [Parameter(Mandatory)] [System.Collections.IDictionary] $Definition
    )

    $resourceGroupName = $Settings.ResourceGroupName
    $containerGroupName = $Settings.ContainerGroupName
    Assert-ContainerGroupAbsent -ResourceGroupName $resourceGroupName -ContainerGroupName $containerGroupName
    $succeeded = $false
    try {
        Publish-K6ContainerGroup -ResourceGroupName $resourceGroupName -Definition $Definition
        $exitCode = Wait-ContainerTerminated -ResourceGroupName $resourceGroupName -ContainerGroupName $containerGroupName `
            -TimeoutMinutes $Settings.TimeoutMinutes
        Show-ContainerLog -ResourceGroupName $resourceGroupName -ContainerGroupName $containerGroupName
        Save-K6Result -RunName $RunName
        $succeeded = $true
    }
    catch {
        Show-ContainerLogAfterFailure -ResourceGroupName $resourceGroupName -ContainerGroupName $containerGroupName
        throw
    }
    finally {
        Unpublish-K6ContainerGroup -ResourceGroupName $resourceGroupName -ContainerGroupName $containerGroupName `
            -WarnOnFailure:(-not $succeeded)
    }

    Write-Information -MessageData "Container $($script:ContainerName) exited with code $exitCode."
    return $exitCode
}

$scriptPath = Get-K6ScenarioScript -Scenario $Scenario
$configPath = Initialize-K6ScenarioConfig -Scenario $Scenario

Assert-AzCliSignedIn
$outputs = Get-DeploymentOutput -DeploymentName $DeploymentName
$resourceGroup = Get-ResourceGroup -ResourceGroupName $outputs.resourceGroupName
Write-Information -MessageData "Resource group: $($outputs.resourceGroupName) ($($resourceGroup.location))"
Write-Information -MessageData "Sender API: $($outputs.senderApiName) ($($outputs.senderApiHostName))"
Write-Information -MessageData "Container subnet: $($outputs.containerSubnetId)"
Assert-ContainerInstancesAvailable -Location $resourceGroup.location
$apiKey = Get-SenderApiKey -KeyVaultName $outputs.keyVaultName -SecretName $outputs.apiKeySecretName

$names = Get-AciResourceName -ResourceGroup $resourceGroup -ResourceGroupName $outputs.resourceGroupName -StorageAccountName $StorageAccountName
Initialize-ResourceProvider -Namespace $script:StorageNamespace
Initialize-StorageAccount -ResourceGroupName $outputs.resourceGroupName -Name $names.StorageAccount -Location $resourceGroup.location
Initialize-FileShare -ResourceGroupName $outputs.resourceGroupName -StorageAccountName $names.StorageAccount
$storageAccountKey = Get-StorageAccountKey -ResourceGroupName $outputs.resourceGroupName -StorageAccountName $names.StorageAccount

$settings = [pscustomobject]@{
    Scenario = $Scenario
    ResourceGroupName = $outputs.resourceGroupName
    Location = $resourceGroup.location
    SubnetId = $outputs.containerSubnetId
    ContainerGroupName = $names.ContainerGroup
    StorageAccountName = $names.StorageAccount
    StorageAccountKey = $storageAccountKey
    Image = $K6Image
    Cpu = $Cpu
    MemoryInGb = $MemoryInGb
    TimeoutMinutes = $TimeoutMinutes
}
$runName = Get-K6RunName -Scenario $Scenario
$definition = Get-ContainerGroupDefinition -Settings $settings -RunName $runName `
    -SenderApiHostName $outputs.senderApiHostName -ApiKey $apiKey
$exitCode = Invoke-WithStorageCredential -StorageAccountName $names.StorageAccount -StorageAccountKey $storageAccountKey -Action {
    Publish-K6File -RunName $runName -ConfigPath $configPath | Out-Null
    Invoke-K6ContainerRun -Settings $settings -RunName $runName -Definition $definition
}

if ($exitCode -ne 0) {
    throw "k6 run of $scriptPath in Azure Container Instances failed with exit code $exitCode (99 means a threshold was crossed)."
}

Write-Information -MessageData "k6 run $runName finished successfully."
