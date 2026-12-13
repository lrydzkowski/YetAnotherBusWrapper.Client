# 09: Network access restrictions

**What to build:** Only the client IP and the load test subnet can reach the
Sender API, and only the client IP can reach the consumer APIs.

**Blocked by:** 08 (Core Azure infrastructure and app deployment)

**Status:** done

- [x] VNet with one subnet delegated to Azure Container Instances, with the
      `Microsoft.Web` service endpoint.
- [x] Sender API access restrictions allow the subnet and the client IP and
      deny everything else.
- [x] Consumer API access restrictions allow only the client IP.
- [x] SCM site restrictions match the main site.
- [x] Bicep outputs the container subnet ID.
- [x] `az bicep build` and the Bicep linter report no warnings.

## Comments

Implemented in `infra/modules/network.bicep` (new), `infra/modules/web-app.bicep`
and `infra/main.bicep`.

### Decisions

- VNet `vnet-<prefix>-<env>` (`10.10.0.0/16`) with one subnet
  `snet-<prefix>-aci-<env>` (`10.10.0.0/24`), delegated to
  `Microsoft.ContainerInstance/containerGroups` with the `Microsoft.Web`
  service endpoint. The spec lists no network parameters, so the ranges are
  named variables in `main.bicep`, not parameters. The subnet is declared
  inline in the VNet, so a redeploy does not delete it.
- `web-app.bicep` takes `allowedIpAddressRanges` (required) and
  `allowedSubnetIds` (default empty) and builds `Allow` rules from them
  (IP rules from priority 100, subnet rules from 200).
  `ipSecurityRestrictionsDefaultAction` is `Deny`. The SCM site uses
  `scmIpSecurityRestrictionsUseMain: true`, and its own default action is
  also `Deny`, so it stays closed even if the main rules are later separated.
- The client IP becomes `<ip>/32`. The Sender API gets the client IP and the
  container subnet. The consumer APIs get only the client IP.
- New output `containerSubnetId`, built with `resourceId` from the subnet
  name. The existing `clientIpAddress` output stays (deploy-infra prints it
  in the summary).
- `deploy-apps.ps1` still works: zip deploy goes through the SCM site and
  health polling hits the main site, both from the client IP. App Service's
  internal health check and Always On are not affected by access
  restrictions. If the client's public IP changes after `deploy-infra.ps1`,
  rerun it before `deploy-apps.ps1`, or deploys will get 403.

### Checks run

- Bicep CLI 0.49.2 (standalone `bicep.exe`, the compiler `az bicep` uses):
  `bicep build main.bicep`, `bicep lint` on `main.bicep`, every module and
  `main.bicepparam` (with `CLIENT_IP_ADDRESS` set), and `bicep build-params`
  report no errors or warnings. `az bicep build` itself was not run because
  Azure CLI is not installed on the build VM.
- `dotnet build -c Release` succeeded and `dotnet test` passed 91 of 91. No
  C# code changed.
- Code review (standards and spec sub-agents): no hard violations or spec
  gaps. Applied suggestions: subnet ID built from its name instead of
  `subnets[0]`, one shared `clientIpAddressRanges` variable, named CIDR
  variables.
- Not run: a real deployment to Azure (out of scope in the spec).
