# 02: Topic path: topic send to Topic Consumer API

**What to build:** A message sent through the Sender API's topic endpoint
reaches the Topic Consumer API through its subscription.

**Blocked by:** 01 (Walking skeleton: queue send to Queue Consumer API)

**Status:** done

- [x] Shared contracts include `TopicTestMessage` (`Id`, `SentAt`,
      `Payload`).
- [x] Sender API exposes `POST /messages/topic`, which sends one message and
      returns `202 Accepted`.
- [x] Topic Consumer API registers a library consumer on one subscription of
      the topic and increments the received counter tagged with the consumer
      (topic).
- [x] Topic and subscription names come from configuration, with the same
      provisioning settings as the queue.
- [x] Integration test proves a topic send is consumed by the Topic Consumer
      API.
- [x] `dotnet build` and `dotnet test` pass.

## Comments

Decisions made during the unattended implementation run on 2026-12-09:

- New project `YetAnotherBusWrapper.Client.TopicConsumerApi` with an
  explicit `Program` class in its own namespace, like the Queue Consumer API,
  so the test project can host all three applications. It is added to the
  `.slnx` and referenced by the integration test project. Its launch profile
  uses port 5182.
- Configuration shape: `ServiceBus:Topic` holds `LogicalName`, `TopicName`,
  `CreateOnStartup`, `DeleteOnShutdown` and `UseInstanceSuffix`, and is bound
  together with the shared `ServiceBus` section (connection strings) onto the
  library's `TopicOptions`, exactly like the queue. `ServiceBus:Subscription`
  holds `LogicalName`, `SubscriptionName` and the same three provisioning
  settings, and is bound alone onto `SubscriptionOptions`, which has no
  connection-string properties (the library takes them from the topic).
  Defaults: topic `load-test-topic` / `sbt-load-test`, subscription
  `load-test-subscription` / `sbs-load-test`, `CreateOnStartup=true`,
  `DeleteOnShutdown=false`, `UseInstanceSuffix=false`.
- The hosting module gains `AddTopicSender<TMessage>` and
  `AddTopicConsumer<TConsumer, TMessage>`. The consumer method also registers
  the topic (and therefore an unused `IMessageSender<TopicTestMessage>`),
  because the library's `AddTopicConsumer` resolves the topic from the
  message type's topic registration. The Sender API calls
  `AddYetAnotherBusWrapper` once for the queue and once for the topic. The
  library shares one registry and one hosted service across calls, so this
  is safe.
- Because the whole `ServiceBus:Subscription` section is bound,
  `MaxConcurrentCalls` and `PrefetchCount` would already bind there if
  present. They are not in `appsettings.json`, so the library defaults
  apply. The queue consumer still binds no `QueueConsumerOptions`. Ticket 05
  should add both consumers' processing settings together.
- `POST /messages/topic` mirrors the queue endpoint: no body, one message
  with an empty payload, `202 Accepted` with no body. Ticket 03 adds the
  request shape.
- The consumer tag stays a private string constant in each consumer
  (`queue`, `topic`). Ticket 01 planned to revisit this when the second value
  arrived. Ticket 05 adds the failed-messages counter and latency histogram
  with the same tag, which is a better point to decide whether
  `ConsumerMetrics` should own the values.
- The test emulator configuration now defines topic `sbt-load-test` with
  subscription `sbs-load-test`. `ServiceBusApiFactory` overrides both names
  and sets `CreateOnStartup=false` for them, as it does for the queue.
  `SendTopicMessageTests` uses the metric names as literals, following
  ticket 01.
- Code review (standards and spec, in parallel): no missing acceptance
  criteria. A reported LF line-ending problem in the JSON files was a false
  positive. A byte count shows every changed file uses CRLF. The duplication
  between the queue and topic endpoints, consumers and tests is kept
  because the spec asks for one feature folder per endpoint.
- Checks run: `dotnet build YetAnotherBusWrapper.Client.slnx` (0 warnings,
  0 errors), `dotnet test --solution YetAnotherBusWrapper.Client.slnx`
  (2 passed, Docker emulator), and
  `dotnet format YetAnotherBusWrapper.Client.slnx --verify-no-changes`
  for `src/` and `tests/` (clean). A temporary change that removed the send
  call from the topic endpoint made the topic test fail, then the change was
  reverted. No commit was made, as this run required.
