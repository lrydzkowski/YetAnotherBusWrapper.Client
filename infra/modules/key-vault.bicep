@description('Azure region for the Key Vault.')
param location string

@description('Name of the Key Vault.')
@maxLength(24)
param keyVaultName string

@description('Name of the Service Bus namespace whose connection strings are stored as secrets.')
param serviceBusNamespaceName string

@description('Name of the namespace authorization rule with Send and Listen rights.')
param sendListenRuleName string

@description('Name of the namespace authorization rule with Manage rights.')
param manageRuleName string

@description('Name of the secret holding the Send/Listen connection string.')
param sendListenSecretName string

@description('Name of the secret holding the Manage connection string.')
param manageSecretName string

resource serviceBusNamespace 'Microsoft.ServiceBus/namespaces@2024-01-01' existing = {
  name: serviceBusNamespaceName
}

resource sendListenRule 'Microsoft.ServiceBus/namespaces/authorizationRules@2024-01-01' existing = {
  parent: serviceBusNamespace
  name: sendListenRuleName
}

resource manageRule 'Microsoft.ServiceBus/namespaces/authorizationRules@2024-01-01' existing = {
  parent: serviceBusNamespace
  name: manageRuleName
}

resource keyVault 'Microsoft.KeyVault/vaults@2024-11-01' = {
  name: keyVaultName
  location: location
  properties: {
    tenantId: subscription().tenantId
    sku: {
      family: 'A'
      name: 'standard'
    }
    enableRbacAuthorization: true
    enableSoftDelete: true
    softDeleteRetentionInDays: 90
    enablePurgeProtection: true
    publicNetworkAccess: 'Enabled'
  }
}

resource sendListenSecret 'Microsoft.KeyVault/vaults/secrets@2024-11-01' = {
  parent: keyVault
  name: sendListenSecretName
  properties: {
    value: sendListenRule.listKeys().primaryConnectionString
  }
}

resource manageSecret 'Microsoft.KeyVault/vaults/secrets@2024-11-01' = {
  parent: keyVault
  name: manageSecretName
  properties: {
    value: manageRule.listKeys().primaryConnectionString
  }
}

output keyVaultName string = keyVault.name
