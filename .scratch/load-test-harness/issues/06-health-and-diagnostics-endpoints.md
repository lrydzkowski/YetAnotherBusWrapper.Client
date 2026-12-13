# 06: Health and diagnostics endpoints

**What to build:** Each application exposes a dependency-free liveness
endpoint, a readiness endpoint with the library's health checks, and a
protected endpoint that forces a full garbage collection and reports heap
statistics.

**Blocked by:** 04 (Sender API key protection)

**Status:** done

- [x] `/health/live` returns healthy without touching Service Bus.
- [x] `/health/ready` includes the library's health checks for the entities
      each application registers.
- [x] `POST /diagnostics/gc` requires the API key, forces a full blocking
      compacting collection including the large object heap, and returns
      before and after values for total heap, gen 2 size, LOH size, working
      set and gen 0/1/2 collection counts.
- [x] All three applications expose these through the shared hosting module;
      the consumer APIs get their own API key setting.
- [x] Integration tests cover both health endpoints and the diagnostics
      endpoint with and without a key.

## Comments

- The shared hosting module has `AddHealthAndDiagnostics()` and
  `MapHealthAndDiagnosticsEndpoints()`. They wrap `AddHealthEndpoints` and
  `MapHealthEndpoints` (in `Health/`) and `AddGarbageCollectionDiagnostics`
  and `MapGarbageCollectionDiagnosticsEndpoint` (in `Diagnostics/`). All
  three `Program.cs` files call them.
- `/health/live` uses `Predicate = _ => false`, so it runs no checks and
  never touches Service Bus. `/health/ready` runs every registered check,
  including the library's `AddYetAnotherBusWrapper()` checks for the
  entities each app registers. Both endpoints write JSON with the overall
  `status` and a `checks` array (name, status, description, duration). The
  default plain-text writer would not show which checks ran. Unhealthy
  returns `503`. The endpoints are not key protected, as the spec says.
  Check descriptions include entity names, which ticket 09's network
  restrictions should cover.
- `POST /diagnostics/gc` uses the existing `RequireApiKey()` filter. It
  sets `GCLargeObjectHeapCompactionMode.CompactOnce` and calls
  `GC.Collect(MaxGeneration, Forced, blocking: true, compacting: true)`,
  then `WaitForPendingFinalizers` and a second full compacting collection.
  The second collection reclaims objects released by finalizers, which
  serves the goal of separating real leaks from uncollected memory.
- Heap statistics: total heap is `GC.GetTotalMemory(false)` and working set
  is `Environment.WorkingSet`, both current. Gen 2 size and LOH size come
  from `GC.GetGCMemoryInfo().GenerationInfo[2|3].SizeAfterBytes`. .NET has
  no public API for the current size of one generation, so the "before"
  gen 2 and LOH values are as of the last GC. The "after" values are exact
  because they describe the forced collection.
- The consumer APIs now call `AddApiKeyProtection()` and have their own
  `"ApiKey": ""` setting, which uses the same `ApiKey` configuration key as
  the sender but a separate value per app. With `ValidateOnStart`, a
  consumer API now fails to start without a key. Deployment (tickets 08
  and 14) must create and supply a key for each consumer app, not only for
  the Sender API.
- Tests: `HealthEndpointsTests` covers liveness on all three apps, readiness
  check names per app (sender: queue and topic; queue consumer: queue;
  topic consumer: topic and subscription), and a missing topic that makes
  readiness `503` while liveness stays `200`. `GcDiagnosticsTests` covers a
  correct key on all three apps (collection counts increase and values are
  populated), a missing or wrong key (`401`), and consumer startup failure
  without a key. A shared `IServiceBusApi` interface and a
  `CreateClientWithApiKey` extension replace the helper that
  `SenderApiKeyTests` had.
- Checks run: solution build (warnings as errors), full integration suite
  (76 passed), `dotnet format whitespace --verify-no-changes`, and a
  two-axis code review. Applied findings: collect, wait for finalizers,
  collect again; a shared API key client helper; a consumer startup-failure
  test. Not applied: replacing the string app selector in `TestApplication`
  with a type (it is test-only and fails fast with a clear message), and
  removing the combined hosting extension (it keeps each `Program.cs` short,
  as the spec asks).
- No commit was made, as this run requires.
