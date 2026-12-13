@description('Azure region for the Service Bus namespace.')
param location string

@description('Name of the Service Bus namespace.')
param namespaceName string

@description('Service Bus namespace SKU. Basic is not allowed because it has no topics.')
@allowed([
  'Standard'
  'Premium'
])
param skuName string

@description('Name of the namespace authorization rule with Send and Listen rights.')
param sendListenRuleName string

@description('Name of the namespace authorization rule with Manage rights.')
param manageRuleName string

@description('Resource ID of the Log Analytics workspace that receives metrics and logs.')
param workspaceId string

resource namespace 'Microsoft.ServiceBus/namespaces@2024-01-01' = {
  name: namespaceName
  location: location
  sku: {
    name: skuName
    tier: skuName
    capacity: skuName == 'Premium' ? 1 : null
  }
  properties: {
    minimumTlsVersion: '1.2'
    disableLocalAuth: false
    publicNetworkAccess: 'Enabled'
  }
}

resource sendListenRule 'Microsoft.ServiceBus/namespaces/authorizationRules@2024-01-01' = {
  parent: namespace
  name: sendListenRuleName
  properties: {
    rights: [
      'Send'
      'Listen'
    ]
  }
}

resource manageRule 'Microsoft.ServiceBus/namespaces/authorizationRules@2024-01-01' = {
  parent: namespace
  name: manageRuleName
  properties: {
    rights: [
      'Manage'
      'Send'
      'Listen'
    ]
  }
}

resource diagnosticSettings 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = {
  name: 'send-to-workspace'
  scope: namespace
  properties: {
    workspaceId: workspaceId
    logAnalyticsDestinationType: 'Dedicated'
    metrics: [
      {
        category: 'AllMetrics'
        enabled: true
      }
    ]
    logs: [
      {
        category: 'OperationalLogs'
        enabled: true
      }
    ]
  }
}

output namespaceName string = namespace.name
output sendListenRuleName string = sendListenRule.name
output manageRuleName string = manageRule.name
