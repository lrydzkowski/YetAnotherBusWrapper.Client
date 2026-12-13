# 05: Consumer workload, concurrency and failure injection

**What to build:** Both consumer APIs can simulate slow, CPU-heavy,
allocation-heavy or failing consumers, record end-to-end latency, and take
their concurrency settings from configuration.

**Blocked by:** 02 (Topic path: topic send to Topic Consumer API)

**Status:** done

- [x] Shared consumer workload settings: processing delay in milliseconds,
      CPU work iterations, allocation bytes per message, failure rate from
      0 to 1. All default to 0 and are validated on start.
- [x] An injected failure throws so the library's redelivery and
      dead-letter behavior runs.
- [x] Custom Meter adds a failed-messages counter and an end-to-end latency
      histogram in milliseconds (`SentAt` to the start of handling), tagged
      with the consumer.
- [x] `MaxConcurrentCalls` (default 16) and `PrefetchCount` (default 0) bind
      from configuration for both consumers.
- [x] Integration tests show the latency histogram is recorded and that a
      failure rate of 1 increments the failed counter on each delivery.

## Comments

- The implementation was already in the working tree from an earlier,
  unfinished run. This run checked it against the ticket and spec, ran the
  checks and the code review, and made two small fixes.
- Workload settings live in the `ConsumerWorkload` section and bind to
  `ConsumerWorkloadOptions` with `ValidateDataAnnotations` and
  `ValidateOnStart`. Ranges: the three counts are `>= 0`, `FailureRate` is
  `0..1`. The shared code is in the hosting project:
  `ConsumerWorkload` (allocation, CPU loop, delay, then failure roll) and
  `ConsumerMessageProcessor` (metrics around the workload). Both consumers
  call `ConsumerMessageProcessor.ProcessAsync`.
- An injected failure throws `InjectedConsumerFailureException`. The library
  abandons the message, so it is redelivered until `MaxDeliveryCount` and
  then dead-lettered. The tests prove redelivery (exactly 10 failed
  deliveries, the emulator's `MaxDeliveryCount`). They do not read the
  dead-letter queue, because the spec's test list only asks for "increments
  the failed counter and redelivers".
- Any exception from the workload counts as failed, not only injected ones.
  Cancellation during shutdown is not counted.
- Received count and end-to-end latency are recorded on every delivery,
  including redeliveries. "Start of handling" applies to each delivery, and
  the failed counter is per delivery too. Latency is the consumer clock
  minus the sender's `SentAt`, so clock skew between apps shows up in the
  values. On Azure App Service the clocks are NTP-synced, so this is
  accepted.
- `ConsumerMetrics` now owns the meter name, instrument names and the
  `consumer` tag name. The tag values (`queue`, `topic`) stay as private
  constants in each consumer. Tests keep using literals, following
  tickets 01 and 02, so a renamed metric breaks the tests on purpose.
- `MaxConcurrentCalls` (16) and `PrefetchCount` (0) are set in code with
  `Configure` before `Bind`, so configuration overrides them. Code review
  pointed out that ticket 02 asked for them in configuration, so both
  `appsettings.json` files now list them under `ServiceBus:Queue` and
  `ServiceBus:Subscription`.
- `ConsumerConcurrencyTests` reads the library's named options from the
  container. The spec prefers tests of external behavior only, but
  concurrency and prefetch have no reliable external signal against the
  emulator. These tests are a deliberate exception.
- The failure roll uses `Random.Shared`. Only rates 0 and 1 are tested,
  because fractional rates are non-deterministic by design.
- Code review fix: with `AllocationBytesPerMessage = 0` the workload
  allocated `new byte[0]` on every message. It now returns an empty array
  without allocating, so the default adds no allocation to the profile.
- Review findings not acted on: duplicated queue/topic tests and the two
  `ApplyDefaultProcessingSettings` overloads (the library's
  `QueueConsumerOptions` and `SubscriptionOptions` share no base type), and
  the timing-based grace period in the failure tests (it matches the
  existing tests).
- Checks run: `dotnet build YetAnotherBusWrapper.Client.slnx` (0 warnings,
  0 errors), `dotnet test --solution YetAnotherBusWrapper.Client.slnx`
  (55 passed, Service Bus emulator in Docker), and
  `dotnet format YetAnotherBusWrapper.Client.slnx --verify-no-changes`
  (clean). No commit was made, as this run required.
