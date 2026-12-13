#Requires -Version 7.0
[CmdletBinding()]
param(
    [string] $DeploymentName = 'load-test-harness',

    [string] $ArtifactsDirectory = (Join-Path -Path $PSScriptRoot -ChildPath '..' -AdditionalChildPath 'artifacts', 'deploy'),

    [ValidateRange(1, 3600)]
    [int] $HealthTimeoutSeconds = 600
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$InformationPreference = 'Continue'

Import-Module (Join-Path $PSScriptRoot 'AzureCli.psm1') -Force

$script:RepositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$script:SecretsOfficerRole = 'Key Vault Secrets Officer'
$script:KeyVaultReferencePrefix = '@Microsoft.KeyVault('
$script:HealthPath = '/health/ready'
$script:RetryCount = 10
$script:RetryDelaySeconds = 30
$script:HealthPollSeconds = 10

function Get-WebAppDefinition {
    param([Parameter(Mandatory)] [pscustomobject] $Outputs)

    return @(
        [pscustomobject]@{
            DisplayName = 'Queue Consumer API'
            ProjectName = 'YetAnotherBusWrapper.Client.QueueConsumerApi'
            WebAppName = $Outputs.queueConsumerApiName
            HostName = $Outputs.queueConsumerApiHostName
        },
        [pscustomobject]@{
            DisplayName = 'Topic Consumer API'
            ProjectName = 'YetAnotherBusWrapper.Client.TopicConsumerApi'
            WebAppName = $Outputs.topicConsumerApiName
            HostName = $Outputs.topicConsumerApiHostName
        },
        [pscustomobject]@{
            DisplayName = 'Sender API'
            ProjectName = 'YetAnotherBusWrapper.Client.SenderApi'
            WebAppName = $Outputs.senderApiName
            HostName = $Outputs.senderApiHostName
        }
    )
}

function Invoke-WithRetry {
    param(
        [Parameter(Mandatory)] [string] $Description,
        [Parameter(Mandatory)] [scriptblock] $Action
    )

    for ($attempt = 1; $attempt -le $script:RetryCount; $attempt++) {
        try {
            return & $Action
        }
        catch {
            if ($attempt -eq $script:RetryCount) {
                throw
            }

            Write-Warning "$Description failed (attempt $attempt of $($script:RetryCount)): $($_.Exception.Message) Retrying in $($script:RetryDelaySeconds) s."
            Start-Sleep -Seconds $script:RetryDelaySeconds
        }
    }
}

function Grant-KeyVaultSecretsOfficer {
    param([Parameter(Mandatory)] [string] $KeyVaultName)

    $userObjectId = Invoke-AzCli -Arguments @('ad', 'signed-in-user', 'show', '--query', 'id', '--output', 'tsv')
    $keyVaultId = Invoke-AzCli -Arguments @('keyvault', 'show', '--name', $KeyVaultName, '--query', 'id', '--output', 'tsv')
    $assignmentIds = @(Invoke-AzCliJson -Arguments @(
            'role', 'assignment', 'list',
            '--assignee', $userObjectId,
            '--role', $script:SecretsOfficerRole,
            '--scope', $keyVaultId,
            '--query', '[].id'
        ))
    if ($assignmentIds.Count -gt 0) {
        Write-Information -MessageData "Signed-in user $userObjectId already has $($script:SecretsOfficerRole) on $KeyVaultName."
        return
    }

    Write-Information -MessageData "Granting $($script:SecretsOfficerRole) on $KeyVaultName to signed-in user $userObjectId."
    Invoke-AzCli -Arguments @(
        'role', 'assignment', 'create',
        '--assignee-object-id', $userObjectId,
        '--assignee-principal-type', 'User',
        '--role', $script:SecretsOfficerRole,
        '--scope', $keyVaultId,
        '--output', 'none'
    ) | Out-Null
}

function Initialize-ApiKeySecret {
    param(
        [Parameter(Mandatory)] [string] $KeyVaultName,
        [Parameter(Mandatory)] [string] $SecretName
    )

    $secretNames = @(Invoke-WithRetry -Description "Listing secrets in $KeyVaultName" -Action {
            Invoke-AzCliJson -Arguments @(
                'keyvault', 'secret', 'list',
                '--vault-name', $KeyVaultName,
                '--query', '[].name'
            )
        })
    if ($secretNames -contains $SecretName) {
        Write-Information -MessageData "Secret $SecretName already exists in $KeyVaultName; keeping it."
        return
    }

    Write-Information -MessageData "Creating secret $SecretName in $KeyVaultName."
    $secretFile = New-TemporaryFile
    try {
        $apiKey = [Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
        [System.IO.File]::WriteAllText($secretFile.FullName, $apiKey)
        Invoke-AzCli -Arguments @(
            'keyvault', 'secret', 'set',
            '--vault-name', $KeyVaultName,
            '--name', $SecretName,
            '--file', $secretFile.FullName,
            '--encoding', 'utf-8',
            '--output', 'none'
        ) | Out-Null
    }
    finally {
        Remove-Item -LiteralPath $secretFile.FullName -Force
    }
}

function Sync-KeyVaultReference {
    param(
        [Parameter(Mandatory)] [string] $ResourceGroupName,
        [Parameter(Mandatory)] [string] $WebAppName
    )

    $settings = @(Invoke-AzCliJson -Arguments @(
            'webapp', 'config', 'appsettings', 'list',
            '--resource-group', $ResourceGroupName,
            '--name', $WebAppName
        ))
    $references = @($settings | Where-Object { "$($_.value)".StartsWith($script:KeyVaultReferencePrefix) } |
            ForEach-Object { [ordered]@{ name = $_.name; value = $_.value; slotSetting = $false } })
    if ($references.Count -eq 0) {
        return
    }

    Write-Information -MessageData "Reapplying $($references.Count) Key Vault references on $WebAppName so App Service fetches the secrets again."
    $settingsFile = New-TemporaryFile
    try {
        ConvertTo-Json -InputObject $references | Set-Content -LiteralPath $settingsFile.FullName -Encoding utf8NoBOM
        Invoke-AzCli -Arguments @(
            'webapp', 'config', 'appsettings', 'set',
            '--resource-group', $ResourceGroupName,
            '--name', $WebAppName,
            '--settings', "@$($settingsFile.FullName)",
            '--output', 'none'
        ) | Out-Null
    }
    finally {
        Remove-Item -LiteralPath $settingsFile.FullName -Force
    }
}

function Build-WebAppPackage {
    param(
        [Parameter(Mandatory)] [string] $ProjectName,
        [Parameter(Mandatory)] [string] $ArtifactsDirectory
    )

    $projectFile = Join-Path -Path $script:RepositoryRoot -ChildPath 'src' -AdditionalChildPath $ProjectName, "$ProjectName.csproj"
    $publishDirectory = Join-Path $ArtifactsDirectory $ProjectName
    $packageFile = Join-Path $ArtifactsDirectory "$ProjectName.zip"
    foreach ($path in @($publishDirectory, $packageFile)) {
        if (Test-Path -LiteralPath $path) {
            Remove-Item -LiteralPath $path -Recurse -Force
        }
    }

    Write-Information -MessageData "Publishing $projectFile to $publishDirectory"
    & dotnet publish $projectFile --configuration Release --output $publishDirectory | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish of $ProjectName failed with exit code $LASTEXITCODE."
    }

    [System.IO.Compression.ZipFile]::CreateFromDirectory($publishDirectory, $packageFile)
    Write-Information -MessageData "Created package $packageFile"

    return $packageFile
}

function Send-WebAppPackage {
    param(
        [Parameter(Mandatory)] [string] $ResourceGroupName,
        [Parameter(Mandatory)] [string] $WebAppName,
        [Parameter(Mandatory)] [string] $PackageFile
    )

    Write-Information -MessageData "Zip deploying $PackageFile to $WebAppName"
    Invoke-AzCli -Arguments @(
        'webapp', 'deploy',
        '--resource-group', $ResourceGroupName,
        '--name', $WebAppName,
        '--src-path', $PackageFile,
        '--type', 'zip',
        '--output', 'none'
    ) | Out-Null
}

function Wait-WebAppHealthy {
    param(
        [Parameter(Mandatory)] [string] $HostName,
        [Parameter(Mandatory)] [int] $TimeoutSeconds
    )

    $healthUrl = "https://$HostName$($script:HealthPath)"
    $deadline = [DateTimeOffset]::UtcNow.AddSeconds($TimeoutSeconds)
    Write-Information -MessageData "Waiting up to $TimeoutSeconds s for $healthUrl to return 200"
    while ([DateTimeOffset]::UtcNow -lt $deadline) {
        $statusCode = Get-HealthStatusCode -Url $healthUrl
        if ($statusCode -eq [int][System.Net.HttpStatusCode]::OK) {
            Write-Information -MessageData "$healthUrl is healthy."
            return
        }

        Write-Information -MessageData "$healthUrl returned $statusCode; retrying in $($script:HealthPollSeconds) s."
        Start-Sleep -Seconds $script:HealthPollSeconds
    }

    throw "$healthUrl did not return 200 within $TimeoutSeconds s."
}

function Get-HealthStatusCode {
    [OutputType([int])]
    param([Parameter(Mandatory)] [string] $Url)

    try {
        $response = Invoke-WebRequest -Uri $Url -TimeoutSec 30 -SkipHttpErrorCheck
        return [int]$response.StatusCode
    }
    catch [System.Net.Http.HttpRequestException], [System.Threading.Tasks.TaskCanceledException] {
        Write-Information -MessageData "$Url did not respond: $($_.Exception.Message)"
        return 0
    }
}

function Publish-WebApp {
    param(
        [Parameter(Mandatory)] [pscustomobject] $WebApp,
        [Parameter(Mandatory)] [string] $ResourceGroupName,
        [Parameter(Mandatory)] [string] $ArtifactsDirectory,
        [Parameter(Mandatory)] [int] $HealthTimeoutSeconds
    )

    Write-Information -MessageData "=== $($WebApp.DisplayName) ($($WebApp.WebAppName))"
    $packageFile = Build-WebAppPackage -ProjectName $WebApp.ProjectName -ArtifactsDirectory $ArtifactsDirectory
    Sync-KeyVaultReference -ResourceGroupName $ResourceGroupName -WebAppName $WebApp.WebAppName
    Send-WebAppPackage -ResourceGroupName $ResourceGroupName -WebAppName $WebApp.WebAppName -PackageFile $packageFile
    Wait-WebAppHealthy -HostName $WebApp.HostName -TimeoutSeconds $HealthTimeoutSeconds
}

Assert-AzCliSignedIn
$outputs = Get-DeploymentOutput -DeploymentName $DeploymentName
Write-Information -MessageData "Resource group: $($outputs.resourceGroupName)"
Write-Information -MessageData "Key Vault: $($outputs.keyVaultName)"

New-Item -ItemType Directory -Path $ArtifactsDirectory -Force | Out-Null
$resolvedArtifactsDirectory = (Resolve-Path -LiteralPath $ArtifactsDirectory).Path

Grant-KeyVaultSecretsOfficer -KeyVaultName $outputs.keyVaultName
Initialize-ApiKeySecret -KeyVaultName $outputs.keyVaultName -SecretName $outputs.apiKeySecretName
foreach ($webApp in Get-WebAppDefinition -Outputs $outputs) {
    Publish-WebApp -WebApp $webApp -ResourceGroupName $outputs.resourceGroupName `
        -ArtifactsDirectory $resolvedArtifactsDirectory -HealthTimeoutSeconds $HealthTimeoutSeconds
}

Write-Information -MessageData 'All applications deployed.'
