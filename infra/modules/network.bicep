@description('Azure region for the virtual network.')
param location string

@description('Name of the virtual network.')
param virtualNetworkName string

@description('Address space of the virtual network in CIDR notation.')
param addressPrefix string

@description('Name of the subnet delegated to Azure Container Instances.')
param containerSubnetName string

@description('Address range of the container subnet in CIDR notation.')
param containerSubnetAddressPrefix string

resource virtualNetwork 'Microsoft.Network/virtualNetworks@2024-07-01' = {
  name: virtualNetworkName
  location: location
  properties: {
    addressSpace: {
      addressPrefixes: [
        addressPrefix
      ]
    }
    subnets: [
      {
        name: containerSubnetName
        properties: {
          addressPrefix: containerSubnetAddressPrefix
          delegations: [
            {
              name: 'container-instances'
              properties: {
                serviceName: 'Microsoft.ContainerInstance/containerGroups'
              }
            }
          ]
          serviceEndpoints: [
            {
              service: 'Microsoft.Web'
            }
          ]
        }
      }
    ]
  }
}

output containerSubnetId string = resourceId(
  'Microsoft.Network/virtualNetworks/subnets',
  virtualNetwork.name,
  containerSubnetName
)
