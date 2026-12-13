# Load test harness for YetAnotherBusWrapper

Status: ready-for-agent

## Problem Statement

I maintain the YetAnotherBusWrapper library and have no realistic way to see
how it behaves in Azure under sustained load. Its in-process performance
tests compare it with the raw Azure SDK, but they don't show CPU usage,
memory growth, thread pool pressure or queue backlog when a real ASP.NET
Core application on App Service sends and consumes messages for hours. Without
that, I can't tell whether the library leaks memory, burns CPU in its retry
path, or slows down end-to-end delivery. Building the applications, Azure
infrastructure, load tests and monitoring queries by hand every time is slow
and error-prone.

## Solution

A self-contained repository with:

- Three ASP.NET Core applications built on the library:
  - the Sender API, which sends messages to a queue or a topic on request;
  - the Queue Consumer API, which consumes the queue;
  - the Topic Consumer API, which consumes a subscription of the topic.
- Bicep templates that create a secure, monitored Azure environment for the
  three applications. The library itself provisions the queue, topic and
  subscription when the applications start.
- PowerShell scripts that deploy the infrastructure and applications, run
  load tests and tear everything down.
- k6 load test scenarios (smoke, average load, stress, soak, failure path)
  that run locally or from Azure Container Instances in the same region.
- Application Insights (KQL) queries for spotting CPU, memory, GC, thread
  pool, throughput, latency and backlog problems, including memory leaks
  over a soak test.

## User Stories

1. As the library maintainer, I want a Sender API endpoint that sends
   messages to a queue, so that I can load the library's queue sender.
2. As the library maintainer, I want a Sender API endpoint that sends
   messages to a topic, so that I can load the library's topic sender.
3. As the library maintainer, I want to set how many messages one request
   sends, so that I can stress the library without HTTP becoming the
   bottleneck.
4. As the library maintainer, I want to set the payload size of each
   message, so that I can see how message size affects CPU, memory and
   latency.
5. As the library maintainer, I want to choose the send mode (one at a time
   or as a single collection), so that I can compare the library's two send
   code paths.
6. As the library maintainer, I want the Sender API to return the send
   status and message IDs, so that I can check what the library reported.
7. As the library maintainer, I want invalid requests (count or payload size
   out of range, unknown send mode) rejected with a validation problem
   response, so that load tests fail visibly instead of sending nonsense.
8. As the library maintainer, I want the Sender API protected by an API key
   header, so that strangers on the internet can't send messages through my
   namespace.
9. As the library maintainer, I want the Sender API reachable only from my
   IP address and the load test subnet, so that its public endpoint isn't
   open to everyone.
10. As the library maintainer, I want a Queue Consumer API that consumes
    every message from the queue, so that I can measure the library's
    consuming path for queues.
11. As the library maintainer, I want a Topic Consumer API that consumes
    every message from its subscription, so that I can measure the library's
    consuming path for topics.
12. As the library maintainer, I want to set consumer concurrency and
    prefetch count as app settings, so that I can tune throughput without
    redeploying.
13. As the library maintainer, I want an optional processing delay in the
    consumers, so that I can simulate slow consumers and back-pressure.
14. As the library maintainer, I want optional CPU and allocation work in the
    consumers, so that I can separate application load from library
    overhead.
15. As the library maintainer, I want an optional failure rate in the
    consumers, so that I can exercise the library's redelivery and
    dead-letter path.
16. As the library maintainer, I want consumers to record received and
    failed message counts as metrics, so that I can compare consumed volume
    with sent volume.
17. As the library maintainer, I want consumers to record end-to-end latency
    as a histogram metric, so that I can detect when the library falls
    behind.
18. As the library maintainer, I want the library to create the queue, topic
    and subscription when the applications start, so that I don't manage
    entities by hand and also test the library's provisioning.
19. As the library maintainer, I want entities to survive application
    restarts and scale-out, so that messages aren't lost and instances
    compete for the same entity.
20. As the library maintainer, I want provisioning to use a separate Manage
    connection string from the Send/Listen one used for messaging, so that
    data operations run with least privilege.
21. As the library maintainer, I want a liveness endpoint with no
    dependencies, so that App Service health probes don't add Service Bus
    load during measurements.
22. As the library maintainer, I want a readiness endpoint that runs the
    library's health checks, so that I can confirm the entities are
    reachable when I choose to.
23. As the library maintainer, I want a protected endpoint that forces a
    full garbage collection and returns heap statistics, so that I can tell
    a real leak from memory that just hasn't been collected yet.
24. As the library maintainer, I want each application to send .NET runtime
    metrics (GC heap size, gen 2 size, LOH size, collection counts, time in
    GC, allocation rate, thread pool, lock contention, timers) to
    Application Insights, so that I can investigate memory and CPU behavior.
25. As the library maintainer, I want process CPU and memory metrics per
    instance, so that I can attribute load to a specific application.
26. As the library maintainer, I want request and Service Bus dependency
    traces sampled at a configurable rate, so that trace volume doesn't
    distort measurements or cost too much.
27. As the library maintainer, I want logs at Warning and above sent to
    Application Insights with levels configurable per category, so that I
    see library problems without per-message noise.
28. As the library maintainer, I want each application on its own App
    Service plan, so that one application's CPU and memory don't distort
    another's readings.
29. As the library maintainer, I want the plan SKU and instance count as
    parameters, so that I can test bigger machines and competing consumers.
30. As the library maintainer, I want all Service Bus connection strings
    stored only in Key Vault and read by the applications through their
    managed identities, so that secrets never appear in source, app
    settings or deployment outputs.
31. As the library maintainer, I want Application Insights ingestion to use
    Entra ID authentication with local auth disabled, so that no
    instrumentation key can be misused.
32. As the library maintainer, I want the web apps hardened (HTTPS only,
    TLS 1.2 or later, FTP and SCM basic auth off, remote debugging off), so
    that the environment follows Azure security guidance.
33. As the library maintainer, I want Service Bus, App Service plan and web
    app platform metrics and logs sent to the same Log Analytics workspace,
    so that I can join application memory with queue backlog and throttling
    on one timeline.
34. As the library maintainer, I want a daily ingestion cap and a 30-day
    retention on the workspace, so that a long soak test can't produce a
    surprise bill.
35. As the library maintainer, I want one script that deploys the
    infrastructure at subscription scope, so that I can create the whole
    environment with one command.
36. As the library maintainer, I want one script that publishes all three
    applications, consumers first, so that entities exist before the Sender
    API starts sending.
37. As the library maintainer, I want the deploy script to create the Sender
    API key in Key Vault only when it is missing, so that redeploying
    doesn't invalidate my load test configuration.
38. As the library maintainer, I want a script that runs a k6 scenario
    locally, so that I can do quick checks from my machine.
39. As the library maintainer, I want a script that runs a k6 scenario from
    Azure Container Instances in the same region and collects its results,
    so that real load doesn't go through my local proxy.
40. As the library maintainer, I want a script that deletes the resource
    group after confirmation, so that I can stop paying when I'm done.
41. As the library maintainer, I want a smoke scenario, so that I can check
    a fresh deployment works end to end.
42. As the library maintainer, I want an average load scenario at a constant
    arrival rate, so that I can measure steady-state behavior.
43. As the library maintainer, I want a stress scenario that raises the
    arrival rate until errors appear, so that I can find the breaking point.
44. As the library maintainer, I want a two-hour soak scenario, so that I can
    detect memory growth and resource leaks.
45. As the library maintainer, I want a failure path scenario paired with
    consumer failure injection, so that I can measure the cost of
    redelivery and dead-lettering.
46. As the library maintainer, I want each k6 scenario to split traffic
    between the queue and topic endpoints by a configurable ratio, and to
    take count, payload size and send mode from configuration, so that I can
    reuse one scenario for many test shapes.
47. As the library maintainer, I want k6 thresholds on failure rate and p95
    latency, so that a run clearly passes or fails.
48. As the library maintainer, I want each k6 run to save an HTML dashboard
    and a JSON summary, so that I can compare runs later.
49. As the library maintainer, I want a query showing the memory trend per
    instance with a fitted slope, so that I can spot leaks.
50. As the library maintainer, I want a query for GC activity, so that I can
    see allocation pressure and gen 2 collections.
51. As the library maintainer, I want a query comparing process CPU with
    plan CPU, so that I can see where CPU goes.
52. As the library maintainer, I want a query for thread pool and timer
    metrics, so that I can detect starvation and timer leaks.
53. As the library maintainer, I want a query for Sender API rate, latency
    percentiles and failures by endpoint and send mode, so that I can see
    how sending behaves.
54. As the library maintainer, I want a query for Service Bus send
    dependency duration and failures, so that I can isolate time spent in
    the SDK.
55. As the library maintainer, I want a query comparing consumed and sent
    rates with end-to-end latency percentiles, so that I can see whether
    consumers keep up.
56. As the library maintainer, I want a query for queue backlog and
    dead-lettered messages from platform metrics, so that I can see
    accumulation the applications can't report.
57. As the library maintainer, I want a query for exceptions and warnings
    grouped by library logger category, so that I can find library errors
    quickly.
58. As the library maintainer, I want a soak test summary query comparing the
    first and last 15 minutes of each key metric, so that I can judge a soak
    run at a glance.
59. As the library maintainer, I want a README covering prerequisites, the
    proxy whitelist hostnames, deployment order, running each scenario,
    using the queries and capturing memory dumps, so that I can repeat the
    process months later.
60. As the library maintainer, I want the applications to build against my
    local working copy of the library, so that I can test changes before
    publishing them.

## Implementation Decisions

### Repository and build

- .NET 10, matching the library's only target framework.
- Applications and a shared contracts project live under a source folder;
  tests under a tests folder. Infrastructure, deployment scripts, k6
  scripts, queries and docs each have their own top-level folder.
- `.slnx` solution, central package management, nullable and implicit
  usings enabled, warnings treated as errors, and a CRLF `.editorconfig`
  aligned with the library's style (file-scoped namespaces, explicit types,
  usings outside the namespace).
- The applications reference the library through a project reference to the
  sibling working copy, because no published package version is confirmed.
- Minimal APIs, one feature folder per endpoint, typed results, OpenAPI
  metadata.

### Modules

- **Shared contracts**: the two message types, `QueueTestMessage` and
  `TopicTestMessage`. Each has `Id`, `SentAt` and `Payload`. Two types are
  needed because the library maps each message type to exactly one entity.
- **Shared hosting module** (used by all three applications): telemetry
  setup, health endpoints, the API key filter, the diagnostics endpoint, and
  binding library options from configuration. Each application's startup
  reads as a short sequence of calls into this module.
- **Sender API**: two send endpoints and a message factory that builds `count`
  messages with generated padding of `payloadSizeBytes`.
- **Queue Consumer API** and **Topic Consumer API**: one library consumer
  each, plus a shared consumer workload component (delay, CPU work,
  allocation work, failure injection) and a consumer metrics component.

### Sender API contract

- `POST /messages/queue` and `POST /messages/topic`.
- Request body: `count` (1 to 100, default 1), `payloadSizeBytes` (0 to
  200,000, default 1024, under the Standard tier's 256 KB message limit),
  `mode` (`single` or `batch`, default `single`).
- `single` calls the library sender once per message; `batch` calls the
  collection overload once.
- Response `202 Accepted` with the library's send status and message IDs.
  Validation errors return `400` with a problem details body. A library send
  failure returns `500` with problem details.
- Every send endpoint requires the `X-Api-Key` header. A missing or wrong key
  returns `401`. The key comes from configuration (a Key Vault reference in
  Azure) and is compared in constant time.

### Library configuration

- One queue, one topic and one subscription. Logical and actual names come
  from configuration.
- Every application sets `CreateOnStartup=true` and `DeleteOnShutdown=false`
  for the entities it registers, with `UseInstanceSuffix=false`.
- `ConnectionString` is the Send/Listen SAS connection string and
  `AdministrationConnectionString` is the Manage one (see ADR 0001).
- Consumer `MaxConcurrentCalls` (default 16) and `PrefetchCount` (default 0)
  bind from configuration.
- Queue and subscription health checks run only on the readiness endpoint.

### Consumer workload and metrics

- Settings: processing delay in milliseconds (default 0), CPU work
  iterations (default 0), allocation bytes per message (default 0), failure
  rate from 0 to 1 (default 0). They are read from configuration so App
  Service setting changes apply after a restart without a redeploy.
- An injected failure throws, so the library's redelivery and dead-letter
  behavior is what's being exercised.
- A custom Meter named after the solution publishes:
  - a received-messages counter;
  - a failed-messages counter;
  - an end-to-end latency histogram in milliseconds (`SentAt` to the start
    of handling).
  Each has a tag for the consumer (queue or topic).

### Health and diagnostics

- `/health/live`: no dependencies, used as the App Service health check path.
- `/health/ready`: includes the library's health checks, called manually.
- `POST /diagnostics/gc`: requires the API key. Records heap statistics,
  forces a full blocking compacting collection (including LOH compaction),
  and returns before and after values: total heap, gen 2 size, LOH size,
  working set, and gen 0/1/2 collection counts.

### Telemetry

- Azure Monitor OpenTelemetry distro for ASP.NET Core, authenticated with the
  app's managed identity through a token credential.
- Meters collected: the built-in .NET runtime meter, ASP.NET Core and Kestrel
  meters, process instrumentation for CPU and memory, and the custom consumer
  Meter.
- Traces include the Azure SDK's Service Bus activity source and are sampled
  at a configurable ratio (default 10%). Metrics are not sampled.
- Logs go to Application Insights at Warning and above by default, with
  per-category overrides from configuration.
- Cloud role name set per application so queries can filter by app.

### Infrastructure (Bicep)

- Subscription-scoped main template that creates the resource group and calls
  modules. Parameters: region (default `polandcentral`), name prefix,
  environment (default `perf`), plan SKU (default P0v3), instance count
  (default 1), Service Bus SKU (default Standard), consumer settings, trace
  sampling ratio, workspace daily cap (default 5 GB) and retention (default
  30 days), and the allowed client IP. A `.bicepparam` file holds defaults.
- Names follow `<type>-<prefix>-<app>-<env>` from the Cloud Adoption
  Framework.
- **Monitoring:** Log Analytics workspace and a workspace-based Application
  Insights resource with local auth disabled. Each web app's managed
  identity gets Monitoring Metrics Publisher on Application Insights.
- **Service Bus:** a Standard namespace with minimum TLS 1.2. Local auth stays
  enabled because the library needs SAS. Two namespace-level authorization
  rules: Send/Listen, and Manage (which includes Send and Listen). No
  entities are declared in Bicep; the library provisions them.
- **Key Vault:** RBAC authorization, soft delete and purge protection on.
  Bicep writes both Service Bus connection strings as secrets by reading the
  authorization rule keys within the deployment, so the values never leave
  Azure or appear in outputs. Each web app's managed identity gets Key Vault
  Secrets User. The deploying user needs a data role to create the API key
  secret; the deployment script grants Key Vault Secrets Officer to the
  signed-in principal.
- **Compute:** three Linux App Service plans and three web apps:
  - .NET 10 runtime, Always On;
  - system-assigned managed identity;
  - HTTPS only, minimum TLS 1.2, FTPS disabled;
  - basic auth publishing credentials disabled for FTP and SCM;
  - remote debugging off;
  - health check path `/health/live`;
  - app settings use Key Vault references for secrets.
- **Network:** a VNet with one subnet delegated to Azure Container Instances
  and the `Microsoft.Web` service endpoint. The Sender API's access
  restrictions allow that subnet and the client IP and deny everything else.
  The consumer APIs deny everything except the client IP, since they only
  need inbound access for manual health and diagnostics calls. SCM site
  restrictions match the main site.
- **Diagnostic settings:**
  - Service Bus: all metrics and operational logs;
  - plans: all metrics;
  - web apps: all metrics and console logs.
  All go to the workspace.
- Outputs: resource group name, web app names and hostnames, Key Vault name,
  container subnet ID. No secrets.

### Deployment scripts (PowerShell 7 with Azure CLI)

- `deploy-infra`: runs the subscription deployment with the parameter file.
  Detects the caller's public IP when none is given.
- `deploy-apps`: publishes each application in Release, zips it, and deploys
  with Azure CLI zip deploy using Entra authentication. Order: Queue Consumer
  API, then Topic Consumer API, waiting for each to report healthy; then the
  Sender API. Creates the Sender API key secret (32 random bytes, base64)
  only if it doesn't exist.
- `run-k6-local`: reads the Sender API hostname from the deployment and the
  API key from Key Vault, then runs the chosen scenario through the local
  k6, passing both as environment variables.
- `run-k6-aci`: creates a container group from the official k6 image in the
  delegated subnet, mounts the scripts and a results share from a storage
  account it creates, runs the chosen scenario, waits for it to finish,
  downloads results and deletes the container group. Secrets are passed as
  secure environment variables.
- `remove-infra`: deletes the resource group after interactive confirmation,
  with a switch to skip the prompt.
- All scripts fail fast (strict mode, stop on error, exit codes from the
  Azure CLI checked) and print the resource names they act on.

### k6

- TypeScript scripts run natively by k6 with no compile step. Layout follows
  the existing AsyncJobsTemplate load tests: a requests module with one
  function per endpoint, typed models, configuration JSON files with
  committed `_sample` templates, numbered scenario scripts and a results
  folder.
- Scenarios use arrival-rate executors:
  - `01-smoke`: 1 request per second for 1 minute;
  - `02-average-load`: constant rate for 5 minutes;
  - `03-stress`: ramping rate until errors appear;
  - `04-soak`: constant moderate rate for 2 hours;
  - `05-failure-path`: run while consumer failure injection is enabled.
- Each scenario reads from configuration the queue/topic split ratio, count,
  payload size and send mode, plus the rate and duration.
- Thresholds: `http_req_failed` below 1% and `p(95)` request duration below
  500 ms. Custom trends per endpoint.
- Results: the built-in web dashboard HTML export and a JSON summary from
  `handleSummary`. No remote module imports, so runs work behind the proxy.

### Queries

Ten `.kql` files, each starting with a comment that states what to look for,
written against the Application Insights schema with platform metrics from
the workspace where needed:

1. Memory trend per instance with a fitted slope.
2. GC activity.
3. CPU, process vs plan.
4. Thread pool, lock contention and timers.
5. Sender API rate, latency percentiles and failures by endpoint and send
   mode.
6. Service Bus send dependency duration and failures.
7. Consumed vs sent rate and end-to-end latency percentiles.
8. Queue and subscription backlog and dead-lettered messages.
9. Exceptions and warnings by library logger category.
10. Soak test summary comparing the first and last 15 minutes.

### Documentation

- README: prerequisites (PowerShell 7, Azure CLI with Bicep, .NET 10 SDK,
  k6, Docker for tests), proxy whitelist hostnames, deployment order, running
  each scenario, query usage, capturing memory dumps through App Service
  diagnostics, and teardown.
- The glossary and ADR 0001 already exist and must be followed.

## Testing Decisions

- Good tests check external behavior only: HTTP requests and responses in,
  and the metrics and responses the applications emit out. No test-only
  hooks, no mocking of the library, no assertions on private types.
- **Main seam:** integration tests host the Sender API and the relevant
  consumer API in-process with `WebApplicationFactory`, connected to a single
  Testcontainers Service Bus emulator. A test sends HTTP requests to the
  Sender API and confirms handling through the custom Meter using
  `MetricCollector`. Covered behaviors:
  - queue and topic sends reach their consumers in both send modes with the
    expected count;
  - validation failures return `400`;
  - a missing or wrong API key returns `401`;
  - end-to-end latency is recorded;
  - failure injection increments the failed counter and redelivers;
  - `/health/live` and `/health/ready` respond;
  - `/diagnostics/gc` requires the API key and returns heap statistics.
- The emulator may not support administration operations. Tests define
  entities in the emulator configuration and run with `CreateOnStartup=false`,
  following how the library's own integration tests set up the emulator.
- Prior art: the library's integration tests (xUnit v3, Verify,
  Testcontainers with the Service Bus emulator, a shared host builder) and
  LexicaNext's `WebApplicationFactory` integration tests.
- **Bicep:** `az bicep build` and the Bicep linter with no warnings.
- **PowerShell:** PSScriptAnalyzer with default rules, when installed.
- **k6:** `k6 inspect` on each scenario to validate syntax and options.
- **KQL:** no automated tests; checked by hand against the deployed
  workspace after the first smoke run.
- **Markdown:** markdownlint with default rules.

## Out of Scope

- Managed identity or RBAC authentication to Service Bus (blocked by the
  library; see ADR 0001).
- Service Bus Premium, private endpoints and App Service VNet integration.
  The SKU stays a parameter, but no private networking is built.
- Sessions, scheduled messages, duplicate detection and multiple
  subscriptions per topic.
- Azure Load Testing, Grafana dashboards and Azure Workbooks.
- CI/CD pipelines. Deployment is by local scripts only.
- Running the deployment or k6 against Azure as part of building this
  repository.
- Any change to the library itself.

## Further Notes

- Facts to confirm during implementation, not assumed:
  - .NET 10 runtime availability on App Service Linux in the chosen region;
  - P0v3 and Container Instances availability in `polandcentral`;
  - the Azure Monitor OpenTelemetry distro version's API for token
    credentials and trace sampling;
  - native TypeScript support and the dashboard export options in the k6
    version used;
  - whether the Service Bus emulator supports administration operations.
- The machine running the scripts sends HTTP through a proxy that only
  allows whitelisted hostnames. Any hostname the scripts or tests need must
  be listed in the README.
- The consumer defaults (16 concurrent calls, no prefetch) differ from the
  library defaults (1 and 0) on purpose, so a single instance can keep up
  with the average load scenario.
