# 13: Platform diagnostics and KQL queries

**What to build:** Platform metrics land in the shared workspace, and ten
queries let me investigate CPU, memory, GC, thread pool, throughput, latency
and backlog, including memory leaks over a soak test.

**Blocked by:** 08 (Core Azure infrastructure and app deployment)

**Status:** done

- [x] Diagnostic settings send Service Bus metrics and operational logs, plan
      metrics, and web app metrics and console logs to the workspace.
- [x] Ten `.kql` files, each starting with a comment saying what to look for:
      memory trend per instance with a fitted slope; GC activity; CPU,
      process vs plan; thread pool, lock contention and timers; Sender API
      rate, latency percentiles and failures by endpoint and send mode;
      Service Bus send dependency duration and failures; consumed vs sent
      rate with end-to-end latency percentiles; queue and subscription
      backlog and dead-lettered messages; exceptions and warnings by library
      logger category; soak test summary comparing the first and last 15
      minutes.
- [x] Queries use the metric and instrument names actually emitted by ticket
      07 and the custom Meter.
- [x] `az bicep build` and the Bicep linter report no warnings.

## Comments

Implemented in `infra/` (diagnostic settings), `queries/` (ten `.kql` files) and
the Sender API (send mode tagging).

### Decisions

- Diagnostic settings are named `send-to-workspace` and target the shared
  workspace (`monitoring.outputs.workspaceId`). Service Bus: `AllMetrics` and
  `OperationalLogs` with `logAnalyticsDestinationType: 'Dedicated'`, so logs
  land in `AZMSOperationalLogs` instead of `AzureDiagnostics`. Plans:
  `AllMetrics`. Web apps: `AllMetrics` and `AppServiceConsoleLogs`. They live in
  `service-bus.bicep` and `web-app.bicep`, each with a new `workspaceId` param.
- Queries live in a new top-level `queries/` folder, numbered `01` to `10` in
  the order of the ticket. Each starts with a "Look for" comment and `let`
  parameters (`startTime`, `endTime`, `timeBin`).
- Send mode was only in the request body, so no telemetry could group by it.
  The Sender API now adds a `yabw.send_mode` tag to the
  `http.server.request.duration` metric (through `IHttpMetricsTagsFeature`) and
  to the request `Activity` (which becomes `AppRequests.Properties`). Query 05
  takes exact counts, averages and maximums from the unsampled metric, and
  percentiles from sampled `AppRequests`. Requests rejected before the handler
  (400, 401) have no send mode. Covered by `SendModeTaggingTests`.
- Names were checked against the resolved packages, not guessed: .NET 10
  `System.Runtime` instruments (strings in the 10.0.11 shared framework),
  `OpenTelemetry.Instrumentation.Process` 1.15.1-beta.1 (`process.cpu.time`,
  `process.cpu.count`, `process.memory.usage`, `process.thread.count`), and the
  custom Meter (`yabw.client.consumer.*`, tag `consumer`).
- Decompiled `Azure.Monitor.OpenTelemetry.Exporter` 1.8.3 (the version the
  distro resolves). It writes metrics to `AppMetrics` with Name = instrument name
  and tag keys unchanged. Counters and histograms use delta temporality (60 s
  export), so the queries sum them per bin and divide by the bin length.
  UpDownCounters stay cumulative, so the queries average them. Histograms carry
  only sum, count, min and max, so percentiles must come from sampled traces.
- Decompiled `Azure.Messaging.ServiceBus` 7.21.0. Processor links carry no
  `enqueuedTime`, so the exporter's `timeSinceEnqueued` is never set.
  `ServiceBusProcessor.ProcessMessage` takes the message's `Diagnostic-Id` as
  parent, so query 07 joins consumer requests to the Sender API `Message` spans
  for sampled end-to-end percentiles. Rates, averages and maximums come from the
  unsampled custom Meter.
- Diagnostic settings export Service Bus metrics without the `EntityName`
  dimension. Queries 07, 08 and 10 therefore see namespace totals for the queue
  and subscription together, and the query headers say so. For a split by
  entity, use Metrics explorer.
- Query 03 maps a plan to an application by its name segment (`-sender-`,
  `-queue-consumer-`, `-topic-consumer-`), following the
  `asp-<prefix>-<app>-<env>` naming. A prefix containing those words would
  break the mapping.

### Checks run

- Bicep CLI 0.49.2 (the standalone CLI from ticket 08): `bicep build
  main.bicep` and `bicep lint` on `main.bicep` and every module report no errors
  or warnings. `az bicep build` itself was not run because Azure CLI is not
  installed on the build VM.
- KQL: all ten files parse and type-check with no diagnostics in
  `Microsoft.Azure.Kusto.Language` 12.4.1, run from a throwaway project outside
  the repo against a declared schema for `AppMetrics`, `AppRequests`,
  `AppDependencies`, `AppTraces`, `AppExceptions` and `AzureMetrics`. They were
  not run against a real workspace. As the spec says, check them by hand after
  the first smoke run, especially the Service Bus metric names in
  `AzureMetrics` and the request and dependency names.
- .NET: `dotnet build` reports 0 warnings and 0 errors.
  `dotnet format --verify-no-changes` passes on the changed projects.
  `dotnet test`: 97 of 97 passed. In one earlier full run,
  `ConsumerConcurrencyTests.TopicConsumerApi_ShouldBindConcurrency_WhenConfigured`
  failed once (a 10 s timeout). It passed in the next full run and in two
  isolated runs. It is unrelated to this change and looks timing-sensitive.
- A two-axis code review (standards and spec) ran. Fixed after review: the test
  namespace no longer shadows the production class `SendModeTelemetry`, query 05
  reports `ServerErrorPercent` instead of mixing 4xx responses into failures,
  query 07 states its one-subscription assumption, and Service Bus logs go to the
  resource-specific table.
