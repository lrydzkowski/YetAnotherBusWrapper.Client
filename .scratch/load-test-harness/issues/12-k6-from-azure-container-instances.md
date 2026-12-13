# 12: k6 from Azure Container Instances

**What to build:** One script runs any k6 scenario from Azure Container
Instances in the delegated subnet and brings the results back.

**Blocked by:** 09 (Network access restrictions), 10 (k6 smoke test run
locally)

**Status:** done

- [x] `run-k6-aci.ps1` creates a storage account and file share if missing,
      uploads the k6 scripts and configuration, and creates a container group
      from the official k6 image in the delegated subnet.
- [x] The Sender API hostname and API key are passed as secure environment
      variables.
- [x] The script waits for the run to finish, downloads the results into the
      local results folder, and deletes the container group.
- [x] Container exit code and logs are reported; a failed run makes the
      script fail.
- [x] PSScriptAnalyzer passes when installed. Confirm Container Instances
      availability in the default region.

## Comments

### Confirmed: Container Instances in `polandcentral` (2026-12-12)

- `az provider show --namespace Microsoft.ContainerInstance --query
  "resourceTypes[?resourceType=='containerGroups'].locations"` lists
  `Poland Central`.
- `Assert-ContainerInstancesAvailable` in `run-k6-aci.ps1` strips spaces
  and lowercases each location before comparing, so `Poland Central`
  matches the resource group location `polandcentral`. No script change
  was needed.
- The 6 `PSProvideCommentHelp` findings on `K6Scenario.psm1` are accepted,
  the same as on `AzureCli.psm1`.
- Still open: no k6 run in Azure yet. The first real run should still check
  that `az container create --file` accepts the generated definition and
  that the subnet can pull `grafana/k6` (see "Risks for the first Azure
  run").

### Originally ready-for-human

Everything is implemented and passes the local checks. Two items need
someone with an Azure session:

- **Container Instances in `polandcentral` is not confirmed.** Azure CLI is
  not installed on the build VM. The Microsoft Learn region availability URL
  now redirects to the resource and quota limits page, which lists no
  regions. The script checks availability on every run
  (`az provider show --namespace Microsoft.ContainerInstance`, then the
  `containerGroups` locations), so the first run settles it. To confirm by
  hand, run `az provider show --namespace Microsoft.ContainerInstance
  --query "resourceTypes[?resourceType=='containerGroups'].locations"` and
  look for `Poland Central`. Note the result here and tick the last
  criterion.
- **No run in Azure yet.** The spec puts that out of scope for the build. The
  first real run should check two things the dry run could not: that
  `az container create --file` accepts the generated definition, and that
  the subnet can pull `grafana/k6` from Docker Hub (see "Risks" below).

### Implementation notes

- `deploy/run-k6-aci.ps1 [-Scenario 01-smoke] [-DeploymentName
  load-test-harness] [-K6Image grafana/k6:2.4.0] [-StorageAccountName ...]
  [-Cpu 2] [-MemoryInGb 4] [-TimeoutMinutes 180]` does the following:
  1. checks the scenario exists and creates `config/<scenario>.json` from
     the sample when missing, the same as `run-k6-local.ps1`;
  2. reads the deployment outputs, the resource group location and the API
     key from Key Vault;
  3. checks Container Instances availability in that location, and
     registers the `Microsoft.ContainerInstance` provider if it is not
     registered;
  4. creates the storage account (Standard_LRS, StorageV2, TLS 1.2, HTTPS
     only, no public blob access) and the `k6` file share (5 GiB, created
     through `share-rm`) when missing;
  5. uploads `k6/src` and `config/<scenario>.json` to
     `k6/<scenario>-<timestamp>/` on the share, and creates its `results`
     directory;
  6. creates container group `ci-<prefix>-k6-<env>` in the delegated subnet
     (restart policy Never), with the share mounted at `/mnt/k6`, running
     `k6 run --quiet /mnt/k6/<run>/src/<scenario>.ts`;
  7. polls every 15 s until the container terminates, prints its logs and
     exit code, downloads every file in `<run>/results` to `k6/results`,
     and deletes the container group;
  8. throws when the exit code is not 0 (99 means a threshold was crossed).
- Secrets: `SENDER_API_HOST_NAME` and `SENDER_API_KEY` are `secureValue`
  environment variables. To keep the API key and the storage account key
  off command lines, the container group definition is written as JSON to
  a temporary file and passed with `az container create --file`. The file
  is deleted in a `finally` block. The azure-cli source
  (`_create_update_from_file` in `container/custom.py`) loads the file with
  `yaml.safe_load`, so JSON content parses, and sends it through the
  generic resource client using the file's `apiVersion` (`2023-05-01`).
  Storage data-plane commands get the account key through the
  `AZURE_STORAGE_ACCOUNT` and `AZURE_STORAGE_KEY` environment variables,
  which are set only for the upload, run and download, then restored.
- Results: `K6_SUMMARY_JSON_PATH` and `K6_WEB_DASHBOARD_EXPORT` point at
  `/mnt/k6/<run>/results/<run>-summary.json` and `-dashboard.html`, so the
  local file names match `run-k6-local.ps1`. A missing dashboard (k6 skips
  it for very short runs) produces a warning, not a failure.
- Failure handling:
  - if the wait or download fails, the script prints the container logs
    when it can, then deletes the group;
  - five consecutive failed status polls stop the wait;
  - after a failed run, a failed delete is only a warning (with the delete
    command), so the original error is not hidden;
  - the group is also deleted on Ctrl+C, because deletion is in `finally`;
  - if `ci-<prefix>-k6-<env>` already exists, the script stops rather than
    replacing a run that may still be in progress.
- `k6 run --quiet` hides the per-second progress lines, so a 2-hour soak
  does not produce thousands of log lines. The summary that
  `handleSummary` prints is still logged.
- Shared helpers moved from `run-k6-local.ps1` to a new
  `deploy/K6Scenario.psm1`: scenario lookup, config initialisation,
  reading the API key, run naming and result file naming. The behaviour of
  `run-k6-local.ps1` did not change.

### Decisions

- Names are derived from the `rg-<prefix>-<env>` resource group name:
  - the container group is `ci-<prefix>-k6-<env>`;
  - the storage account is `st<prefix><env><6 hex chars>`, where the suffix
    comes from a SHA-256 of the resource group ID, because storage account
    names are global. `-StorageAccountName` overrides it if the name is
    taken.
  The Bicep outputs were left unchanged, so no infrastructure redeploy is
  needed.
- One container group name per environment, so only one ACI run at a time.
- Each run's folder (scripts, config, results) stays on the share. It holds
  a copy of the inputs for each run and is removed with the resource group.
- Defaults are 2 vCPU and 4 GB (max 4 and 16), and a 180-minute timeout,
  which covers the 2-hour soak scenario. The image is pinned to
  `grafana/k6:2.4.0`, the version the scenarios were verified with.
  `docker manifest inspect` confirmed the tag has a linux/amd64 image.
- Registering the `Microsoft.ContainerInstance` provider is a subscription
  write that the ticket does not ask for. It was kept because container
  group creation needs the provider, and the script prints when it does
  this.

### Risks for the first Azure run

- Image pull and outbound access. `infra/modules/network.bicep` uses the
  `2024-07-01` VNet API and does not set `defaultOutboundAccess`, so the
  subnet should still get default outbound access to Docker Hub and,
  through the `Microsoft.Web` service endpoint, the Sender API. If Azure
  makes the subnet private, the container will stay in a waiting state
  (for example `ErrImagePull`) until the timeout. The polling output shows
  that state. Fixing it would need a NAT gateway or an image in Azure
  Container Registry.
- The local proxy must allow `<account>.file.core.windows.net`, used for
  the upload and download, in addition to `management.azure.com`. The
  README (ticket 14) should list it.

### Checks run

- PSScriptAnalyzer 1.25.0 (imported from the release nupkg in Temp, as in
  ticket 10): 0 findings on `run-k6-aci.ps1` and `run-k6-local.ps1`.
  `K6Scenario.psm1` has 6 `PSProvideCommentHelp` findings, one per exported
  function, the same as the existing `AzureCli.psm1`. Adding comment help
  would conflict with the no-explanatory-comments rule, so they were left
  for a decision.
- End-to-end dry runs. A stubbed `az` kept the file share in a local folder
  and ran the generated container definition in real Docker
  (`grafana/k6:2.4.0`, share mounted at `/mnt/k6`) against a local stub of
  the Sender API:
  - smoke for 1 minute: thresholds passed, the dashboard and summary were
    downloaded, the group was deleted and the script succeeded;
  - wrong API key: exit code 99, logs printed, summary downloaded, group
    deleted, script failed;
  - `az container create` failing, and every status poll failing: logs
    attempted, group deleted, original error reported;
  - existing storage account and share, and an unregistered provider;
  - in every run, the definition file was deleted and the storage
    environment variables were restored.
- `run-k6-local.ps1` dry-run with its earlier harness after the refactor:
  passed, and an unknown scenario was still rejected.
- `npm run typecheck` in `k6/` passes. No k6 scripts changed.
- Not run: `dotnet build` and `dotnet test` (no .NET changes), any Azure
  command (no Azure CLI or session).
- Code review (standards and spec axes). Applied: capped status-poll
  retries, logs shown on failed runs, a failed delete no longer hides the
  original error, the `file list` `type` field (not documented) replaced
  with `--exclude-dir`, pipeline output guarded around the exit code,
  `.json` extension for the definition file, `pscustomobject` settings,
  shared result file naming. Not applied: moving `Get-SenderApiKey` to
  `AzureCli.psm1` (it was moved as is from the k6 script), extracting the
  settings object into a helper, and merging the environment variable
  save-and-restore code of the two scripts (they set different variables
  in different places).
