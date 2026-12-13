using 'main.bicep'

param location = 'polandcentral'
param prefix = 'yabw2'
param environmentName = 'perf'
param appServicePlanSku = 'P0v3'
param instanceCount = 1
param serviceBusSku = 'Standard'
param consumerMaxConcurrentCalls = 16
param consumerPrefetchCount = 0
param consumerProcessingDelayMilliseconds = 0
param consumerCpuWorkIterations = 0
param consumerAllocationBytesPerMessage = 0
param consumerFailureRate = '0'
param traceSamplingRatio = '0.1'
param workspaceDailyQuotaGb = 5
param workspaceRetentionInDays = 30
param clientIpAddress = readEnvironmentVariable('CLIENT_IP_ADDRESS')
