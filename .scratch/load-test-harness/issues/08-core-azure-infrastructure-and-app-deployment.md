# 08: Core Azure infrastructure and app deployment

**What to build:** One command creates a secure, monitored Azure environment
and another publishes all three applications to it, consumers first.
Follow ADR 0001 for Service Bus authentication.

**Blocked by:** 03, 05, 06, 07

**Status:** done

- [x] Subscription-scoped Bicep with modules and a `.bicepparam` file;
      parameters as listed in the spec (region default `polandcentral`,
      prefix, environment default `perf`, plan SKU default P0v3, instance
      count, Service Bus SKU, consumer settings, sampling ratio, workspace
      cap and retention, client IP). Names follow
      `<type>-<prefix>-<app>-<env>`.
- [x] Log Analytics workspace (5 GB/day cap, 30-day retention by default) and
      workspace-based Application Insights with local auth disabled.
- [x] Service Bus Standard namespace, minimum TLS 1.2, with a Send/Listen
      rule and a Manage rule. No entities declared in Bicep.
- [x] Key Vault in RBAC mode with purge protection; Bicep writes both
      connection strings as secrets without exposing them in outputs.
- [x] Three Linux plans and web apps: .NET 10, Always On, system-assigned
      identity, HTTPS only, TLS 1.2+, FTPS disabled, FTP and SCM basic auth
      disabled, remote debugging off, health check path `/health/live`,
      secrets through Key Vault references.
- [x] Role assignments: Key Vault Secrets User and Monitoring Metrics
      Publisher for each web app identity.
- [x] `deploy-infra.ps1` runs the deployment and detects the caller's public
      IP when none is given.
- [x] `deploy-apps.ps1` grants the signed-in user Key Vault Secrets Officer,
      creates the API key secret only if missing, then publishes and zip
      deploys the Queue Consumer API, Topic Consumer API (each waiting for
      healthy) and finally the Sender API.
- [x] Scripts use strict mode, stop on errors, check Azure CLI exit codes and
      print the resources they act on.
- [x] `az bicep build` and the Bicep linter report no warnings;
      PSScriptAnalyzer passes when installed.
- [x] Confirm .NET 10 and P0v3 availability on App Service Linux in the
      default region and note the result.

## Comments

Implemented in `infra/` (Bicep) and `deploy/` (PowerShell). The last
acceptance criterion, .NET 10 and P0v3 availability in `polandcentral`,
could not be checked on the build VM and was confirmed manually afterwards.

### Confirmed: .NET 10 and P0v3 in `polandcentral` (2026-12-12)

- `az webapp list-runtimes --os-type linux --output table` lists
  `.NET 10.0 (LTS)` with config `DOTNETCORE|10.0`, support `Active`, end of
  life 2028-11-14. This matches `linuxFxVersion` in
  `infra/modules/web-app.bicep`.
- `az appservice list-locations --sku P0V3 --linux-workers-enabled` lists
  `Poland Central`. The default `appServicePlanSku = 'P0v3'` stays.
- The manual check found a bug in the runtime check in `deploy-infra.ps1`.
  It looked for the string `DOTNETCORE:10.0`, but the current Azure CLI
  returns objects whose `config` field holds `DOTNETCORE|10.0`, so the check
  would have failed on a real run. The script now queries `[].config` and
  compares against `DOTNETCORE|10.0`. Verified against a stubbed `az` that
  returns the real CLI output shape, for both the passing and failing case.

### Originally not confirmed: .NET 10 and P0v3 in `polandcentral`

- Azure CLI is not installed on the build VM, and there is no signed-in
  Azure session, so `az webapp list-runtimes` and
  `az appservice list-locations` could not run.
- Microsoft Learn did not settle it either (checked 2026-12-09). The
  App Service .NET configuration page and the language support policy page
  do not list .NET 10. The Premium tier page confirms Poland Central for
  Premium v4 only, not Premium v3. The products-by-region page is blocked by
  the proxy. The `app-service-linux-docs` runtime support page returns 404.
- To cover this, `deploy-infra.ps1` checks both before it deploys: it fails
  if `az webapp list-runtimes --os-type linux` does not list
  `DOTNETCORE|10.0` (originally checked as `DOTNETCORE:10.0`, see above),
  or if `az appservice list-locations --sku P0V3
  --linux-workers-enabled` does not include the region in the parameter
  file. Run `deploy-infra.ps1` once (or those two commands), note the result
  here, and tick the last criterion. If P0v3 is missing, change
  `appServicePlanSku` in `infra/main.bicepparam` (for example to `P1v3` or
  `P0v4`).

### Decisions

- Layout: `infra/main.bicep`, `infra/main.bicepparam` and
  `infra/modules/{monitoring,service-bus,key-vault,web-app}.bicep`. The
  scripts are `deploy/deploy-infra.ps1` and `deploy/deploy-apps.ps1`, with
  shared Azure CLI helpers in `deploy/AzureCli.psm1`. `scripts/` stays for
  repository tooling.
- Naming: per-app resources use `<type>-<prefix>-<app>-<env>`, for example
  `app-yabw-queue-consumer-perf` and `asp-yabw-sender-perf`. Shared
  resources have no app, so they use `<type>-<prefix>-<env>`: `rg-`,
  `log-`, `appi-`, `sbns-` and `kv-`. The default prefix is `yabw`. The
  prefix is limited to 8 characters and the environment to 6 so the Key
  Vault name fits in 24 characters.
- Bicep has no float type, so `consumerFailureRate` and `traceSamplingRatio`
  are invariant-culture decimal strings. They become app settings
  unchanged.
- `clientIpAddress` is read in `main.bicepparam` from the
  `CLIENT_IP_ADDRESS` environment variable. `deploy-infra.ps1` sets the
  variable for the duration of the run, either from `-ClientIpAddress` or
  from the detected address, then restores it. Ticket 09 uses this
  parameter for access restrictions. Until then it only feeds a
  `clientIpAddress` output, which keeps the linter free of
  `no-unused-params`.
- Public IP detection calls `https://api.ipify.org`, which
  `-PublicIpServiceUrl` can change. That hostname is not on this VM's proxy
  whitelist (ipify, ifconfig.me, icanhazip and checkip.amazonaws.com all
  return 403). Pass `-ClientIpAddress` or whitelist the host. The README
  (ticket 14) must list it.
- Both Key Vault references and the deploy scripts use one API key secret,
  `api-key`, for all three apps, because the consumers' `/diagnostics/gc`
  also requires the key. Bicep exposes the name as the `apiKeySecretName`
  output, so `deploy-apps.ps1` does not hard-code it.
- Key Vault reference refresh: the apps are created before the `api-key`
  secret exists, and role assignments can take minutes to propagate. App
  Service caches Key Vault references, and only a configuration change
  forces a refetch. So before each zip deploy, `deploy-apps.ps1` reapplies
  the existing Key Vault reference settings unchanged through
  `az webapp config appsettings set --settings @file`. This causes no
  configuration drift from Bicep.
- `deploy-apps.ps1` waits for `/health/ready` rather than `/health/live`, so
  each consumer has provisioned and reached its entity before the Sender API
  is deployed. It also waits for the Sender API, so the run ends with all
  three apps confirmed healthy.
- Secret listing is retried (10 attempts, 30 s apart) to absorb RBAC
  propagation after the Key Vault Secrets Officer grant. The API key is
  written through a temporary file (`--file`), so it never appears on a
  command line.
- JMESPath queries avoid unquoted parentheses such as `length(@)`, because
  `az.cmd` on Windows can misparse them. The scripts return JSON lists and
  count them in PowerShell instead.
- Not requested but added: `clientAffinityEnabled: false` (so scale-out
  instances share load), `http20Enabled`, `scmMinTlsVersion: '1.2'` and
  `SCM_DO_BUILD_DURING_DEPLOYMENT=false`. The Service Bus SKU allows
  `Standard` and `Premium` only, because Basic has no topics.
- Out of scope here and left to later tickets: VNet, subnet and access
  restrictions (09), diagnostic settings (13), and teardown and README (14).

### Note for ticket 14

Purge protection plus a fixed name (`kv-<prefix>-<env>`) means that after
`remove-infra`, redeploying with the same prefix fails while the
soft-deleted vault is retained (90 days). Recover the vault, or use a
different prefix. The teardown script and README should explain this.

### Checks run

- Bicep: Bicep CLI 0.49.2 (the standalone `bicep.exe` from the
  `Azure.Bicep.CommandLine.win-x64` NuGet package, the same compiler
  `az bicep` uses). `bicep build main.bicep`, `bicep lint` on `main.bicep`,
  every module and `main.bicepparam` (with `CLIENT_IP_ADDRESS` set), and
  `bicep build-params` report no errors or warnings. `az bicep build` itself
  was not run because Azure CLI is not installed.
- PowerShell: all three files parse cleanly. Both scripts were dry-run end to
  end against a stubbed `az` command. The runs covered the call sequence,
  the secret-listing retry, secret creation, existing role assignments,
  health polling after a failed request, real `dotnet publish` with zip
  packaging, invalid IP rejection and non-zero `az` exit codes.
  PSScriptAnalyzer is not installed, and `www.powershellgallery.com` is
  blocked by the proxy (403), so it was not run.
- .NET: `dotnet build` (Release) succeeded, and `dotnet test` passed 91 of
  91. No C# code changed.
- Not run: any real deployment to Azure. The spec puts that out of scope.
