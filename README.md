# YetAnotherBusWrapper.Client

A load test harness for the YetAnotherBusWrapper library. It deploys three
ASP.NET Core applications built on the library to Azure App Service, drives
them with k6, and collects CPU, memory, GC, thread pool, throughput,
latency and backlog data in Application Insights.

- The **Sender API** accepts HTTP requests and sends messages to a queue or a
  topic through the library.
- The **Queue Consumer API** handles messages from the queue.
- The **Topic Consumer API** handles messages from the topic's subscription.

Terms follow [GLOSSARY.md](GLOSSARY.md). Library terms (entity, sender,
consumer, provisioning, message type) keep their library meaning. The apps
authenticate to Service Bus with SAS connection strings stored in Key Vault,
because the library does not accept a token credential yet. See
[ADR 0001](docs/adr/0001-sas-connection-strings-in-key-vault.md).

## Contents

- [Repository layout](#repository-layout)
- [Prerequisites](#prerequisites)
- [Proxy whitelist](#proxy-whitelist)
- [Build and test](#build-and-test)
- [Deployment](#deployment)
- [Running load tests](#running-load-tests)
- [Using the queries](#using-the-queries)
- [Capturing memory dumps](#capturing-memory-dumps)
- [Teardown](#teardown)

## Repository layout

- `src/`: the three applications, the shared hosting module and the
  message contracts.
- `tests/`: integration tests that host the applications against the
  Service Bus emulator.
- `infra/`: Bicep templates. `main.bicep` runs at subscription scope and
  `main.bicepparam` holds the parameter values.
- `deploy/`: PowerShell scripts that deploy, run k6 and tear down.
- `k6/`: k6 scenarios in TypeScript, their configuration and results.
- `queries/`: KQL queries for Application Insights and Log Analytics.
- `docs/adr/`: architecture decisions.

## Prerequisites

- PowerShell 7 (`pwsh`). Every script starts with `#Requires -Version 7.0`.
- Azure CLI with Bicep. Install Bicep with `az bicep install` and sign in
  with `az login`. Select the target subscription with
  `az account set --subscription <id>`.
- .NET 10 SDK. `global.json` selects the Microsoft Testing Platform runner
  for `dotnet test`.
- k6 2.4.0 or later on `PATH`, or pass its path with `-K6Path`. The
  scenarios use native TypeScript and `import.meta.resolve`, and were
  verified with k6 2.4.0.
- Docker, for the integration tests. They start the Service Bus emulator
  with Testcontainers.
- Optional: Node.js with npm, to typecheck and format the k6 scripts
  (`npm ci`, then `npm run typecheck` and `npm run format:check` in `k6/`).
- Optional: PSScriptAnalyzer, to lint the PowerShell scripts.

Your account needs rights to create a resource group, role assignments and
resources in the subscription, for example Owner, or Contributor plus User
Access Administrator. `deploy-apps.ps1` grants you Key Vault Secrets Officer
on the vault so the scripts can create and read the API key.

## Proxy whitelist

The machine that runs the scripts may reach the Internet only through a
proxy that allows listed hostnames. Allow these hosts. Names in angle
brackets come from the deployment, for example `app-yabw-sender-perf` or
`kv-yabw-perf` with the default parameters.

Azure CLI and deployment:

- `login.microsoftonline.com`: `az login` and tokens.
- `management.azure.com`: Azure Resource Manager, used by every script.
- `graph.microsoft.com`: `az ad signed-in-user show` in `deploy-apps.ps1`.
- `aka.ms` (and the host it redirects to) and `downloads.bicep.azure.com`:
  `az bicep install` looks up the latest release through `aka.ms` and
  downloads the binary from `downloads.bicep.azure.com`.
- `api.ipify.org`: public IP detection in `deploy-infra.ps1`. Not needed
  when you pass `-ClientIpAddress`.
- `<key-vault>.vault.azure.net`: the API key secret, read and written by
  `deploy-apps.ps1`, `run-k6-local.ps1` and `run-k6-aci.ps1`.
- `<web-app>.scm.azurewebsites.net`: zip deploy of each application.
- `<web-app>.azurewebsites.net`: health polling in `deploy-apps.ps1`, local
  k6 runs against the Sender API, and manual health and diagnostics calls.
- `<storage-account>.file.core.windows.net`: upload of k6 scripts and
  download of results in `run-k6-aci.ps1`.

Build, tests and tools:

- `api.nuget.org`: NuGet restore (`NuGet.config` clears other sources).
- `mcr.microsoft.com` and `*.data.mcr.microsoft.com`: the Service Bus
  emulator image and its SQL dependency, pulled by the integration tests.
- `registry-1.docker.io`, `auth.docker.io` and
  `production.cloudflare.docker.com`: Docker Hub, for the Testcontainers
  resource reaper image. Docker reads its own proxy settings, so set the
  proxy in Docker Desktop as well.
- `registry.npmjs.org`: the k6 typecheck and format tools.
- `github.com` and the release asset hosts it redirects to
  (`objects.githubusercontent.com`, `release-assets.githubusercontent.com`):
  k6 and PSScriptAnalyzer releases.
- `www.powershellgallery.com`: optional, to install PSScriptAnalyzer with
  `Install-Module`.
- `portal.azure.com`: the Azure portal, in a browser, for queries and
  memory dumps.

k6 honors `HTTPS_PROXY`, so local runs go through the proxy. Runs from
Container Instances start inside Azure and pull `grafana/k6` from Docker Hub
there, so they don't use the proxy. When the proxy returns HTTP 403, check
the exact hostname in the error and add it.

## Build and test

```powershell
dotnet build
dotnet test
```

Warnings are errors. The integration tests host the Sender API and a
consumer API in process with `WebApplicationFactory` and connect them to one
Service Bus emulator container. Docker must be running. The tests define
the entities in the emulator configuration and run with
`CreateOnStartup=false`, so they do not cover provisioning.

## Deployment

Deploy in this order. All scripts live in `deploy/`, fail on the first
error, and print the resources they act on. Every script takes
`-DeploymentName` (default `load-test-harness`), the name of the
subscription deployment whose outputs the other scripts read.

### 1. Review the parameters

Edit `infra/main.bicepparam`. Defaults:

- region `polandcentral`;
- prefix `yabw` (up to 8 lowercase letters and digits) and environment
  `perf` (up to 6), so resources are named `<type>-yabw-<app>-perf`, or
  `<type>-yabw-perf` for shared resources such as `rg-yabw-perf` and
  `kv-yabw-perf`;
- App Service plan SKU `P0v3` with 1 instance, one plan per application;
- Service Bus SKU `Standard`;
- consumer settings: `consumerMaxConcurrentCalls` 16, `consumerPrefetchCount`
  0, no processing delay, CPU work, allocation work or failures;
- trace sampling ratio `0.1`; metrics are not sampled;
- workspace daily cap 5 GB and retention 30 days.

The client IP comes from the `CLIENT_IP_ADDRESS` environment variable, which
`deploy-infra.ps1` sets for you.

### 2. Deploy the infrastructure

```powershell
./deploy/deploy-infra.ps1
./deploy/deploy-infra.ps1 -ClientIpAddress 203.0.113.10
```

The script detects your public IP unless you pass `-ClientIpAddress`. It
checks that App Service on Linux offers .NET 10 and that the plan SKU is
available in the region, then runs the subscription deployment and prints
its outputs.

Access restrictions allow only your IP (and, for the Sender API, the
Container Instances subnet). If your public IP changes, run
`deploy-infra.ps1` again before the next step, or the deploys and calls get
HTTP 403.

The template does not declare the queue, topic or subscription. The
applications provision them through the library when they start.

### 3. Deploy the applications

```powershell
./deploy/deploy-apps.ps1
```

The script grants you Key Vault Secrets Officer on the vault, then creates
the `api-key` secret when it is missing. An existing key is kept, so
redeploying does not invalidate your k6 setup. It then publishes each
application in Release and zip deploys it, in this order:

1. Queue Consumer API;
2. Topic Consumer API;
3. Sender API.

After each deploy it waits until `/health/ready` returns 200, so the queue,
topic and subscription exist before the Sender API starts sending.

### Changing consumer settings

Consumer concurrency, prefetch count and the workload settings (processing
delay, CPU work, allocation work, failure rate) are App Service settings.
Change them in `infra/main.bicepparam` and run `deploy-infra.ps1` again. The
apps restart with the new settings; no app redeploy is needed. You can also
change a setting such as `ConsumerWorkload__FailureRate` in the portal, but
the next `deploy-infra.ps1` run overwrites it.

### Calling the applications by hand

All three applications expose:

- `GET /health/live`: no dependencies; the App Service health check path.
- `GET /health/ready`: runs the library's queue and subscription health
  checks.
- `POST /diagnostics/gc`: forces a full blocking, compacting collection
  (including the large object heap) and returns heap statistics before and
  after.

The send endpoints and `/diagnostics/gc` need the `X-Api-Key` header:

```powershell
$outputs = az deployment sub show --name load-test-harness `
    --query properties.outputs | ConvertFrom-Json
$apiKey = az keyvault secret show `
    --vault-name $outputs.keyVaultName.value `
    --name $outputs.apiKeySecretName.value --query value --output tsv
$hostName = $outputs.queueConsumerApiHostName.value
Invoke-RestMethod -Method Post -Uri "https://$hostName/diagnostics/gc" `
    -Headers @{ 'X-Api-Key' = $apiKey }
```

The Sender API takes `POST /messages/queue` and `POST /messages/topic` with
a body like `{ "count": 10, "payloadSizeBytes": 1024, "mode": "batch" }`.
`count` is 1 to 100 and `payloadSizeBytes` 0 to 200,000. The send mode is
`single` (one library call per message) or `batch` (one call for the whole
collection).

## Running load tests

### Scenarios

Each scenario in `k6/src` uses an arrival-rate executor:

- `01-smoke`: 1 request per second for 1 minute; checks a fresh
  deployment end to end.
- `02-average-load`: a constant rate (sample: 50/s) for 5 minutes.
- `03-stress`: a ramping rate (sample: 10/s up to 800/s) that stops once
  errors cross the threshold.
- `04-soak`: the soak test, a constant moderate rate (sample: 20/s) for
  2 hours.
- `05-failure-path`: a constant rate (sample: 10/s) for 5 minutes, run while
  consumer failure injection is on.

Every scenario fails when `http_req_failed` reaches 1% or the p95 request
duration reaches 500 ms. A crossed threshold makes k6 exit with code 99,
and the run scripts then throw.

### Configuration

Each scenario reads `k6/config/<scenario>.json`. When the file is missing,
the run scripts copy it from `<scenario>.json_sample`. The files are
ignored by Git, so edit them freely. They set:

- the rate, time unit and duration (or `startRate` and `stages` for
  stress), and the VU pool (`preAllocatedVUs`, `maxVUs`);
- `queueRatio`, the share of requests that go to the queue endpoint; the
  rest go to the topic endpoint;
- `request`: `count`, `payloadSizeBytes` and `mode` (the send mode), sent
  as the Sender API request body.

Invalid values fail the run at startup with a list of every error.

### Run locally

```powershell
./deploy/run-k6-local.ps1 -Scenario 01-smoke
./deploy/run-k6-local.ps1 -Scenario 02-average-load -K6Path C:\tools\k6.exe
```

The script reads the Sender API hostname from the deployment outputs and the
API key from Key Vault, then runs k6 from the `k6/` folder. It passes both
values as process environment variables (`SENDER_API_HOST_NAME` and
`SENDER_API_KEY`), so the key never appears on a command line. Use local runs
for the smoke scenario and quick checks; heavier load from your machine goes
through the proxy, which then limits the results.

### Run from Container Instances

```powershell
./deploy/run-k6-aci.ps1 -Scenario 04-soak
./deploy/run-k6-aci.ps1 -Scenario 03-stress -Cpu 4 -MemoryInGb 8
```

The script runs k6 from Azure Container Instances in the same region:

1. It creates a storage account (`st<prefix><env><suffix>`, or
   `-StorageAccountName`) and a `k6-runs` file share in the resource group when
   they are missing.
2. It uploads `k6/src` and the scenario configuration to a new run folder
   on the share.
3. It creates the container group `ci-<prefix>-k6-<env>` from
   `grafana/k6:2.4.0` in the delegated subnet, with the API key as a secure
   environment variable.
4. It waits for k6 to finish (default timeout 180 minutes, `-TimeoutMinutes`),
   prints the logs, downloads the results and deletes the container group.

Only one Container Instances run per environment can run at a time. If the
container group already exists, the script stops instead of replacing it.

### Results

Each run writes two files to `k6/results`:

- `<scenario>-<timestamp>-dashboard.html`: the k6 web dashboard export.
  k6 skips it for very short runs.
- `<scenario>-<timestamp>-summary.json`: the end-of-test summary.

### Stress scenario

A stress run that finds the breaking point aborts and exits with 99, so the
script reports a failed run. That is the expected outcome. k6 evaluates the
error rate since the start of the run, so the abort comes after the real
breaking point. Read the breaking point from the dashboard's time series.

### Soak test

Run the soak test from Container Instances. Call `POST /diagnostics/gc` on
each application near the end, then use `01-memory-trend.kql` and
`10-soak-summary.kql`.

### Failure path scenario

Set `consumerFailureRate` in `infra/main.bicepparam` (for example `'0.1'`)
and run `deploy-infra.ps1` before the run. Failed messages are redelivered
until they reach the maximum delivery count and are then dead-lettered. The
Sender API still returns 202, so the usual thresholds apply. Set the rate
back to `'0'` and run `deploy-infra.ps1` again afterwards.

## Using the queries

The `queries/` folder holds ten KQL files:

1. `01-memory-trend.kql`: memory per instance with a fitted slope.
2. `02-gc-activity.kql`: collections, allocation rate and GC pauses.
3. `03-cpu-process-vs-plan.kql`: process CPU against plan CPU.
4. `04-thread-pool-locks-timers.kql`: thread pool, lock contention and
   timers.
5. `05-sender-api-requests.kql`: Sender API rate, latency and failures by
   endpoint and send mode.
6. `06-service-bus-send-dependencies.kql`: Service Bus send duration and
   failures.
7. `07-consumed-vs-sent.kql`: consumed against sent rate, and end-to-end
   latency.
8. `08-service-bus-backlog.kql`: queue and subscription backlog and
   dead-lettered messages.
9. `09-exceptions-and-warnings.kql`: exceptions and warnings by logger
   category.
10. `10-soak-summary.kql`: first against last 15 minutes of a soak test.

To run one:

1. In the Azure portal, open the Log Analytics workspace in the resource
   group and select **Logs**. The queries use the workspace tables
   (`AppMetrics`, `AppRequests`, `AzureMetrics` and others), so run them
   there rather than in Application Insights.
2. Paste the file's contents.
3. Set the `let` parameters at the top to cover the run. Every query has
   `startTime` and `endTime`; most also have `timeBin`. For the soak
   summary, set them to the exact start and end of the soak test.
4. Run it and read the comment at the top of the file, which says what to
   look for.

Notes:

- Rates, counts, averages and maximums come from unsampled metrics.
  Percentiles come from sampled traces (10% by default), so they need enough
  traffic to be stable.
- Service Bus platform metrics arrive without the entity dimension, so
  queries 07, 08 and 10 show namespace totals. Use Metrics explorer on the
  namespace to split by entity.
- The queries were checked for syntax but not against real data. Check them
  after the first smoke run, in particular the Service Bus metric names in
  `AzureMetrics`.

## Capturing memory dumps

Use a memory dump when the queries show memory growth that a forced
collection does not explain.

1. Call `POST /diagnostics/gc` on the application first. If the managed heap
   drops back, the memory was not a leak.
2. In the Azure portal, open the web app and select
   **Diagnose and solve problems**, then **Diagnostic Tools**.
3. Select **Collect a memory dump**, choose a storage account for the dump
   (the run storage account from `run-k6-aci.ps1` or a new one in the
   resource group) and the instance to dump.
4. Download the dump from the storage account and open it in Visual Studio
   or with `dotnet-dump analyze`.

Taking a dump pauses the process and uses a lot of CPU and memory, so the
metrics around that moment are distorted. Mark the time and exclude it from
the analysis.

The Microsoft article
[Capture memory dumps on the Azure App Service platform][memory-dumps]
describes this tool for Windows apps. If it is not offered for
the Linux web app, use SSH instead:

1. Open the web app, select **SSH** (under **Development Tools**) and
   select **Go**. The SCM site accepts only your IP and Microsoft Entra
   sign-in.
2. Find the process ID of the application with `ps aux | grep dotnet`.
3. Run `dotnet-dump collect -p <pid> -o /home/dump.dmp`. If `dotnet-dump`
   is not on `PATH`, look for it in `/tools`.
4. Download `/home/dump.dmp` with the file browser at
   `https://<web-app>.scm.azurewebsites.net/newui`, then delete it, because
   `/home` is shared storage with a quota.

## Teardown

```powershell
./deploy/remove-infra.ps1
./deploy/remove-infra.ps1 -Force
./deploy/remove-infra.ps1 -ResourceGroupName rg-yabw-perf
```

The script reads the resource group name from the deployment outputs (or
takes `-ResourceGroupName`), lists the resources in the group and asks you
to type the group name to confirm. `-Force` skips the prompt. It then
deletes the resource group, including the run storage account, and waits
for the deletion to finish. When the name came from the deployment, it also
deletes the subscription deployment record, so the other scripts stop
reading outputs of deleted resources. Local files in `k6/results` and
`artifacts/` stay.

The Key Vault has purge protection, so after the deletion it stays
soft-deleted and its name stays reserved for 90 days. A later
`deploy-infra.ps1` run with the same prefix and environment fails on the
vault. To deploy again within that time, do one of these:

- Change `prefix` or `environmentName` in `infra/main.bicepparam`. This is
  the simplest option, and the old vault expires on its own.
- Recover the old vault. Run `deploy-infra.ps1` once so the resource group
  exists again, run `az keyvault recover --name <key-vault>`, then run
  `deploy-infra.ps1` again. The recovered vault keeps the old API key, so
  your k6 setup still works.

`az keyvault list-deleted` shows soft-deleted vaults and their scheduled
purge dates.

[memory-dumps]: https://learn.microsoft.com/en-us/troubleshoot/azure/app-service/capture-memory-dumps-app-service
