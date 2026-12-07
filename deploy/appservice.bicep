param appName string
param existingLinuxPlanName string
@description('Azure region of the existing Linux App Service plan.')
param location string
@description('A publicly readable container image reference. Configure registry authentication in App Service for private images.')
param image string
@secure()
param sqlConnectionString string
@secure()
param jwtSigningKey string
param bootstrapEmail string = ''
@secure()
param bootstrapPassword string = ''

resource plan 'Microsoft.Web/serverfarms@2023-12-01' existing = {
  name: existingLinuxPlanName
}

resource portal 'Microsoft.Web/sites@2023-12-01' = {
  name: appName
  location: location
  kind: 'app,linux,container'
  properties: {
    serverFarmId: plan.id
    httpsOnly: true
    siteConfig: {
      linuxFxVersion: 'DOCKER|${image}'
      alwaysOn: true
      healthCheckPath: '/health'
      minTlsVersion: '1.2'
      ftpsState: 'Disabled'
      appSettings: [
        { name: 'ASPNETCORE_ENVIRONMENT', value: 'Production' }
        { name: 'WEBSITES_PORT', value: '8080' }
        { name: 'ConnectionStrings__Portal', value: sqlConnectionString }
        { name: 'Jwt__Key', value: jwtSigningKey }
        { name: 'Bootstrap__Email', value: bootstrapEmail }
        { name: 'Bootstrap__Password', value: bootstrapPassword }
      ]
    }
  }
}

output portalUrl string = 'https://${portal.properties.defaultHostName}'
