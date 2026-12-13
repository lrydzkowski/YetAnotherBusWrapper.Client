targetScope = 'subscription'

@description('Azure region for all resources.')
param location string = 'polandcentral'

@description('Workload prefix used in every resource name. Lowercase letters and digits only.')
@minLength(2)
@maxLength(8)
param prefix string

@description('Environment name used in every resource name.')
@minLength(2)
@maxLength(6)
param environmentName string = 'perf'

@description('SKU of each Linux App Service plan.')
param appServicePlanSku string = 'P0v3'

@description('Number of instances of each App Service plan.')
@minValue(1)
@maxValue(30)
param instanceCount int = 1

@description('Service Bus namespace SKU.')
@allowed([
  'Standard'
  'Premium'
])
param serviceBusSku string = 'Standard'

@description('Maximum number of messages each consumer instance handles concurrently.')
@minValue(1)
param consumerMaxConcurrentCalls int = 16

@description('Number of messages each consumer instance prefetches.')
@minValue(0)
param consumerPrefetchCount int = 0

@description('Delay added to the handling of each message in milliseconds.')
@minValue(0)
param consumerProcessingDelayMilliseconds int = 0

@description('CPU work iterations performed for each message.')
@minValue(0)
param consumerCpuWorkIterations int = 0

@description('Bytes allocated for each message.')
@minValue(0)
param consumerAllocationBytesPerMessage int = 0

@description('Fraction of messages whose handling fails, from 0 to 1, as an invariant culture decimal string.')
param consumerFailureRate string = '0'

@description('Fraction of traces sent to Application Insights, from 0 to 1, as an invariant culture decimal string.')
param traceSamplingRatio string = '0.1'

@description('Daily ingestion cap of the Log Analytics workspace in GB.')
@minValue(1)
param workspaceDailyQuotaGb int = 5

@description('Retention of the Log Analytics workspace in days.')
@minValue(30)
@maxValue(730)
param workspaceRetentionInDays int = 30

@description('Public IP address of the machine allowed to reach the applications.')
@minLength(7)
param clientIpAddress string

var sendListenRuleName = 'send-listen'
var manageRuleName = 'manage'
var sendListenSecretName = 'servicebus-send-listen-connection-string'
var manageSecretName = 'servicebus-manage-connection-string'
var apiKeySecretName = 'api-key'
var keyVaultName = 'kv-${prefix}-${environmentName}'
var clientIpAddressRanges = [
  '${clientIpAddress}/32'
]
var virtualNetworkAddressPrefix = '10.10.0.0/16'
var containerSubnetAddressPrefix = '10.10.0.0/24'

var sharedAppSettings = {
  APPLICATIONINSIGHTS_CONNECTION_STRING: monitoring.outputs.applicationInsightsConnectionString
  SCM_DO_BUILD_DURING_DEPLOYMENT: 'false'
  Telemetry__TraceSamplingRatio: traceSamplingRatio
  ApiKey: keyVaultReference(apiKeySecretName)
  ServiceBus__ConnectionString: keyVaultReference(sendListenSecretName)
  ServiceBus__AdministrationConnectionString: keyVaultReference(manageSecretName)
}

var consumerWorkloadAppSettings = {
  ConsumerWorkload__ProcessingDelayMilliseconds: string(consumerProcessingDelayMilliseconds)
  ConsumerWorkload__CpuWorkIterations: string(consumerCpuWorkIterations)
  ConsumerWorkload__AllocationBytesPerMessage: string(consumerAllocationBytesPerMessage)
  ConsumerWorkload__FailureRate: consumerFailureRate
}

var queueConsumerAppSettings = union(sharedAppSettings, consumerWorkloadAppSettings, {
  ServiceBus__Queue__MaxConcurrentCalls: string(consumerMaxConcurrentCalls)
  ServiceBus__Queue__PrefetchCount: string(consumerPrefetchCount)
})

var topicConsumerAppSettings = union(sharedAppSettings, consumerWorkloadAppSettings, {
  ServiceBus__Subscription__MaxConcurrentCalls: string(consumerMaxConcurrentCalls)
  ServiceBus__Subscription__PrefetchCount: string(consumerPrefetchCount)
})

func keyVaultReference(secretName string) string =>
  '@Microsoft.KeyVault(VaultName=${keyVaultName};SecretName=${secretName})'

resource resourceGroup 'Microsoft.Resources/resourceGroups@2024-03-01' = {
  name: 'rg-${prefix}-${environmentName}'
  location: location
}

module monitoring 'modules/monitoring.bicep' = {
  name: 'monitoring'
  scope: resourceGroup
  params: {
    location: location
    workspaceName: 'log-${prefix}-${environmentName}'
    applicationInsightsName: 'appi-${prefix}-${environmentName}'
    dailyQuotaGb: workspaceDailyQuotaGb
    retentionInDays: workspaceRetentionInDays
  }
}

module serviceBus 'modules/service-bus.bicep' = {
  name: 'service-bus'
  scope: resourceGroup
  params: {
    location: location
    namespaceName: 'sbns-${prefix}-${environmentName}'
    skuName: serviceBusSku
    sendListenRuleName: sendListenRuleName
    manageRuleName: manageRuleName
    workspaceId: monitoring.outputs.workspaceId
  }
}

module keyVault 'modules/key-vault.bicep' = {
  name: 'key-vault'
  scope: resourceGroup
  params: {
    location: location
    keyVaultName: keyVaultName
    serviceBusNamespaceName: serviceBus.outputs.namespaceName
    sendListenRuleName: serviceBus.outputs.sendListenRuleName
    manageRuleName: serviceBus.outputs.manageRuleName
    sendListenSecretName: sendListenSecretName
    manageSecretName: manageSecretName
  }
}

module network 'modules/network.bicep' = {
  name: 'network'
  scope: resourceGroup
  params: {
    location: location
    virtualNetworkName: 'vnet-${prefix}-${environmentName}'
    addressPrefix: virtualNetworkAddressPrefix
    containerSubnetName: 'snet-${prefix}-aci-${environmentName}'
    containerSubnetAddressPrefix: containerSubnetAddressPrefix
  }
}

module queueConsumerApi 'modules/web-app.bicep' = {
  name: 'queue-consumer-api'
  scope: resourceGroup
  params: {
    location: location
    planName: 'asp-${prefix}-queue-consumer-${environmentName}'
    webAppName: 'app-${prefix}-queue-consumer-${environmentName}'
    planSkuName: appServicePlanSku
    instanceCount: instanceCount
    appSettings: queueConsumerAppSettings
    keyVaultName: keyVault.outputs.keyVaultName
    applicationInsightsName: monitoring.outputs.applicationInsightsName
    workspaceId: monitoring.outputs.workspaceId
    allowedIpAddressRanges: clientIpAddressRanges
  }
}

module topicConsumerApi 'modules/web-app.bicep' = {
  name: 'topic-consumer-api'
  scope: resourceGroup
  params: {
    location: location
    planName: 'asp-${prefix}-topic-consumer-${environmentName}'
    webAppName: 'app-${prefix}-topic-consumer-${environmentName}'
    planSkuName: appServicePlanSku
    instanceCount: instanceCount
    appSettings: topicConsumerAppSettings
    keyVaultName: keyVault.outputs.keyVaultName
    applicationInsightsName: monitoring.outputs.applicationInsightsName
    workspaceId: monitoring.outputs.workspaceId
    allowedIpAddressRanges: clientIpAddressRanges
  }
}

module senderApi 'modules/web-app.bicep' = {
  name: 'sender-api'
  scope: resourceGroup
  params: {
    location: location
    planName: 'asp-${prefix}-sender-${environmentName}'
    webAppName: 'app-${prefix}-sender-${environmentName}'
    planSkuName: appServicePlanSku
    instanceCount: instanceCount
    appSettings: sharedAppSettings
    keyVaultName: keyVault.outputs.keyVaultName
    applicationInsightsName: monitoring.outputs.applicationInsightsName
    workspaceId: monitoring.outputs.workspaceId
    allowedIpAddressRanges: clientIpAddressRanges
    allowedSubnetIds: [
      network.outputs.containerSubnetId
    ]
  }
}

output resourceGroupName string = resourceGroup.name
output keyVaultName string = keyVault.outputs.keyVaultName
output apiKeySecretName string = apiKeySecretName
output senderApiName string = senderApi.outputs.webAppName
output senderApiHostName string = senderApi.outputs.hostName
output queueConsumerApiName string = queueConsumerApi.outputs.webAppName
output queueConsumerApiHostName string = queueConsumerApi.outputs.hostName
output topicConsumerApiName string = topicConsumerApi.outputs.webAppName
output topicConsumerApiHostName string = topicConsumerApi.outputs.hostName
output clientIpAddress string = clientIpAddress
output containerSubnetId string = network.outputs.containerSubnetId
