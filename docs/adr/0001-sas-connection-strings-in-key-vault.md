# SAS connection strings in Key Vault instead of managed identity

YetAnotherBusWrapper only accepts Service Bus connection strings, so the
apps authenticate with SAS policies rather than managed identity and RBAC.
To limit the exposure, Bicep writes two connection strings straight into
Key Vault: a Send/Listen string used as each app's `ConnectionString`, and a
Manage string used only as `AdministrationConnectionString` for
provisioning. The apps read both through Key Vault references with their
managed identity. Managed identity is still used for Key Vault and for
Application Insights ingestion. Switch to RBAC once the library accepts a
`TokenCredential`.
