# 07: Telemetry to Application Insights

**What to build:** Each application sends the metrics, sampled traces and
logs needed to investigate CPU, memory and library behavior to Application
Insights, authenticated with its managed identity.

**Blocked by:** 01 (Walking skeleton: queue send to Queue Consumer API)

**Status:** done

- [x] Azure Monitor OpenTelemetry distro configured in the shared hosting
      module with a token credential for Entra ingestion. Verify the API
      against the resolved package version.
- [x] Meters collected: built-in .NET runtime meter, ASP.NET Core and Kestrel
      meters, process CPU and memory instrumentation, and the custom Meter.
- [x] Traces include the Azure SDK Service Bus activity source, sampled at a
      configurable ratio (default 10%); metrics are not sampled.
- [x] Logs go to Application Insights at Warning and above by default, with
      per-category overrides from configuration.
- [x] Each application sets its own cloud role name.
- [x] Telemetry export is skipped when no Application Insights connection
      string is configured, so tests and local runs work.
- [x] Existing integration tests still pass.

## Comments

Implemented in `src/YetAnotherBusWrapper.Client.Hosting/Telemetry/`. Each
Program calls `builder.AddTelemetry(CloudRoleName)` with `sender-api`,
`queue-consumer-api` or `topic-consumer-api`.

Decisions made during the unattended run:

- Packages: `Azure.Monitor.OpenTelemetry.AspNetCore` 1.6.0 (latest) and
  `OpenTelemetry.Instrumentation.Process` 1.15.1-beta.1. The process package
  has no stable release. 1.15.1-beta.1 is the newest version that matches the
  OpenTelemetry 1.15.x the distro depends on. Newer versions require
  `OpenTelemetry.Api` 1.21.
- No `Azure.Identity` reference: in this dependency set
  `ManagedIdentityCredential` is type-forwarded into Azure.Core 1.60, which
  the distro already brings. The credential is
  `ManagedIdentityCredential(ManagedIdentityId.SystemAssigned)`.
  Running locally against a real Application Insights resource (local auth
  disabled) therefore needs a managed identity; local runs without a
  connection string skip export.
- Verified against the decompiled 1.6.0 package: `TracesPerSecond` defaults to
  5 and overrides `SamplingRatio`, so it is set to `null`.
  `EnableTraceBasedLogsSampler` defaults to `true`, which would drop ~90% of
  Warning logs inside unsampled requests, so it is set to `false`.
- Service Bus 7.21 emits to `ActivitySource` only when the AppContext switch
  `Azure.Experimental.EnableActivitySource` is on, so `AddTelemetry` sets it.
  The distro already listens to `Azure.*`; `Azure.Messaging.ServiceBus.*` is
  added explicitly.
- Export is enabled when `APPLICATIONINSIGHTS_CONNECTION_STRING` (the App
  Service setting name) is set. `AzureMonitor:ConnectionString` is not read.
- Sampling ratio: `Telemetry:TraceSamplingRatio` (default 0.1, validated 0-1
  on start).
- Meters: `System.Runtime`, `Microsoft.AspNetCore.Hosting`,
  `Microsoft.AspNetCore.Routing`, `Microsoft.AspNetCore.Diagnostics`,
  `Microsoft.AspNetCore.Server.Kestrel`, process instrumentation and
  `YetAnotherBusWrapper.Client`.
- Logs: a Warning default is added for the `OpenTelemetry` logger provider
  unless `Logging:OpenTelemetry:LogLevel:Default` is configured. Per-category
  overrides go under `Logging:OpenTelemetry:LogLevel:<Category>`; general
  `Logging:LogLevel:<Category>` entries do not affect the Application Insights
  level, because provider-specific rules take precedence.
- Cloud role name comes from `service.name`. `AddService` runs with
  `autoGenerateServiceInstanceId: false` so App Service's
  `WEBSITE_INSTANCE_ID` stays the role instance.
- Test seam: `ServiceBusApiFactory` now also applies overrides with
  `UseSetting`, because `ConfigureAppConfiguration` values are not visible
  while `Program` registers services. `IServiceBusApi` exposes `Services`.

Coverage gap: tests check provider registration, the role name, Azure Monitor
options, the AppContext switch and the logging rules. They do not check which
meters and activity sources the providers subscribe to, because the SDK does
not expose that publicly. No real export to Application Insights was tested.

Checks: `dotnet build` (warnings as errors), `dotnet test` (91 passed),
`dotnet format --verify-no-changes` on changed files, and a two-axis code
review. Review findings that were fixed: random service instance ID, the
orchestration method level, unused public constants, and the missing ASP.NET
Core routing and diagnostics meters.
