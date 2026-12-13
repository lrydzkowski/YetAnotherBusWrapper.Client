# 01: Walking skeleton: queue send to Queue Consumer API

**What to build:** A message sent through the Sender API's queue endpoint
reaches the Queue Consumer API through the library, proven by an integration
test against the Service Bus emulator. This ticket also sets up the
repository conventions every later ticket builds on. See the spec at
`.scratch/load-test-harness/spec.md`, the glossary and ADR 0001.

**Blocked by:** None (can start immediately)

**Status:** done

- [x] .NET 10 solution in `.slnx` format with central package management,
      nullable and implicit usings enabled, warnings treated as errors, and a
      CRLF `.editorconfig` aligned with the library's style.
- [x] Source and tests folders as described in the spec; the applications
      reference the library through a project reference to the sibling
      working copy.
- [x] Shared contracts project with `QueueTestMessage` (`Id`, `SentAt`,
      `Payload`).
- [x] Shared hosting module that binds library options from configuration;
      each application's startup reads as a short sequence of calls into it.
- [x] Sender API exposes `POST /messages/queue`, which sends one message and
      returns `202 Accepted`.
- [x] Queue Consumer API registers a library consumer for the queue and
      increments a received-messages counter on a custom Meter, tagged with
      the consumer (queue).
- [x] Both applications use `ConnectionString` for messaging and
      `AdministrationConnectionString` for provisioning, with
      `CreateOnStartup=true`, `DeleteOnShutdown=false` and
      `UseInstanceSuffix=false` in their default configuration. Queue
      logical and actual names come from configuration.
- [x] Integration test hosts both applications with `WebApplicationFactory`
      against one Testcontainers Service Bus emulator, sends a request and
      confirms the received counter via `MetricCollector`. Entities are
      defined in the emulator configuration with `CreateOnStartup=false`,
      following the library's own integration tests.
- [x] `dotnet build` and `dotnet test` pass.

## Comments

Decisions made during the unattended implementation run on 2026-12-09:

- Both applications use explicit `Program` classes in their own namespaces
  (`YetAnotherBusWrapper.Client.SenderApi.Program` and
  `YetAnotherBusWrapper.Client.QueueConsumerApi.Program`) instead of
  top-level statements. With top-level statements, the test project would
  see two global `Program` types and could not host both applications with
  `WebApplicationFactory`.
- The library is referenced from `..\YetAnotherBusWrapper\src` through the
  `YetAnotherBusWrapperSourceDirectory` property in `Directory.Build.props`.
  The two library projects are also listed in the `.slnx` for navigation.
  Building the solution writes `bin` and `obj` into the sibling working copy.
- Configuration shape: `ServiceBus:ConnectionString` and
  `ServiceBus:AdministrationConnectionString` are shared, and
  `ServiceBus:Queue` holds `LogicalName`, `QueueName`, `CreateOnStartup`,
  `DeleteOnShutdown` and `UseInstanceSuffix`. The hosting module binds both
  sections onto the library's `QueueOptions`, with the queue section taking
  precedence. `LogicalName` is read when the application starts because the
  library needs it at registration. Connection strings are empty in
  `appsettings.json`, so the library's options validation fails startup
  until they are supplied (Key Vault references in Azure, see ADR 0001).
- Meter `YetAnotherBusWrapper.Client`, counter
  `yabw.client.consumer.messages.received` (unit `{message}`), tag
  `consumer=queue`. The test uses these values as literals rather than the
  `ConsumerMetrics` constants, so that a rename breaks the test. KQL queries
  in later tickets will depend on these names.
- `POST /messages/queue` takes no body yet. It sends one message with an
  empty payload and returns `202 Accepted` with no body. Ticket 03 adds the
  request shape, the response body and the message factory.
- Consumer `MaxConcurrentCalls` and `PrefetchCount` binding is left to
  ticket 05.
- The test emulator defines `sbq-load-test` in
  `Common/Emulator/EmulatorConfig.json`, passed through
  `ServiceBusBuilder.WithConfig`, and the test sets `CreateOnStartup=false`
  as this ticket requires. Unlike that wording, the library's own
  integration tests use emulator 2.0.1 with the HTTP administration
  connection string and `CreateOnStartup=true` (for example
  `ClientSharingTests`). The emulator therefore supports administration
  operations, which answers one of the spec's "Facts to confirm". A later
  ticket could add a test that exercises the library's provisioning
  (user story 18).
- Code review: the review found no hard violations and no missing
  acceptance criteria. Kept as is: `AddOpenApi`, `MapOpenApi` and the
  `TimeProvider` registration are single framework calls in the Sender API
  `Program`, so wrapping them in the hosting module would add pass-through
  wrappers. The Hosting project references the
  `Microsoft.AspNetCore.App` framework for the configuration binder now and
  for the health endpoints and API key filter in later tickets. The consumer
  tag is a plain string until the topic consumer (ticket 02) adds a second
  value.
- The `.editorconfig` is copied verbatim from the library. Its `[*]` section
  (CRLF) comes after the Verify `*.verified.*` section (LF) and therefore
  overrides it. This is harmless while Verify isn't used.
- Checks run: `dotnet build YetAnotherBusWrapper.Client.slnx` (0 warnings,
  0 errors), `dotnet test --solution YetAnotherBusWrapper.Client.slnx`
  (1 passed, Docker emulator), and `dotnet format --verify-no-changes`
  on `src/` and `tests/` (clean). A temporary change to a missing queue name
  confirmed that the test's configuration overrides reach both
  applications. No commit was made, as this run required.
