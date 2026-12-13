# 11: Remaining k6 scenarios

**What to build:** Average load, stress, soak and failure path scenarios
reusing the smoke scenario's building blocks.

**Blocked by:** 10 (k6 smoke test run locally)

**Status:** done

- [x] `02-average-load`: constant arrival rate for 5 minutes.
- [x] `03-stress`: ramping arrival rate until errors appear.
- [x] `04-soak`: constant moderate rate for 2 hours.
- [x] `05-failure-path`: intended for runs with consumer failure injection
      enabled; its config sample documents the consumer settings to set.
- [x] Rate and duration for each scenario come from configuration, with the
      same split, count, payload size, send mode and thresholds as the smoke
      scenario.
- [x] `k6 inspect` succeeds for every scenario.

## Comments

### Implementation notes

- New scripts `k6/src/02-average-load.ts`, `03-stress.ts`, `04-soak.ts`
  and `05-failure-path.ts` reuse the smoke building blocks:
  `sendConfiguredMessages` (queue/topic split and request), the
  thresholds, the custom trends and `createSummaryOutputs`.
  `deploy/run-k6-local.ps1` finds them by name, so it needed no change.
- Configuration types: `ScenarioConfig` now holds the fields every
  scenario shares (`timeUnit`, `preAllocatedVUs`, `maxVUs`, `queueRatio`,
  `request`). `ConstantArrivalRateConfig` adds `rate` and `duration`.
  `RampingArrivalRateConfig` adds `startRate` and `stages`
  (`target`, `duration`). `test-data.ts` has one loader per executor,
  `loadConstantArrivalRateConfig` and `loadRampingArrivalRateConfig`, and
  both list every validation error in one message. The smoke config file
  format did not change.
- Sample values (all in `k6/config/*.json_sample`, all configurable):
  - average load: 50 requests per second for 5 minutes;
  - stress: start at 10/s, then 2-minute ramps to 50, 100, 200, 400 and
    800/s, `maxVUs` 1000;
  - soak: 20/s for 2 hours;
  - failure path: 10/s for 5 minutes.
  These are starting points; they were not tuned against the deployed
  P0v3 plan.
- Stress: "until errors appear" is implemented with the same threshold
  expression as the other scenarios (`http_req_failed` `rate<0.01`), with
  `abortOnFail: true` and `delayAbortEval: '30s'`, so k6 stops the run once
  the threshold is crossed. Limitations to know when reading results:
  - k6 evaluates the threshold on the error rate since the start of the
    run, not a recent window. After a long healthy ramp, a modest error
    rate takes a while to push the cumulative rate over 1%, so the abort
    time comes after the real breaking point. Read the breaking point from
    the dashboard time series.
  - A stress run that finds the breaking point exits with 99, and
    `run-k6-local.ps1` reports it as a failed run. That is expected for this
    scenario. Worth mentioning in the README (ticket 14).
- Failure path: JSON has no comments, so `05-failure-path.json_sample` has
  a `consumerSettings` object that k6 ignores. It documents setting
  `consumerFailureRate` in `infra/main.bicepparam` (the
  `ConsumerWorkload__FailureRate` app setting of both consumers),
  redeploying with `deploy/deploy-infra.ps1`, and setting it back to `'0'`
  afterwards. The Sender API still returns 202 when consumers fail, so the
  usual thresholds apply.

### Checks run

- `npm run typecheck` and `prettier --check .` in `k6/` pass.
- `k6 inspect` (k6 v2.4.0, sample configs, `-e` env vars) exits 0 for all
  five scenarios, and shows the expected executor, rate, duration or
  stages, and thresholds. `k6 inspect` does not read system environment
  variables, so the variables were passed with `-e`.
- An invalid stress config (negative `startRate`, missing or bad `stages`)
  fails with a message listing every error.
- Stress runs against the local Python stub of the Sender API from ticket
  10 (never against Azure): with a wrong API key (every request fails), the
  run aborted after 33 s with exit code 99; with the right key, a 2-minute
  ramp from 2/s to 10/s passed all checks and thresholds.
- Not run: `dotnet build` and `dotnet test`, because no .NET code changed.
  No runs against the deployed Sender API (Azure CLI is not installed
  here). The temporary `config/*.json` files used for checks were deleted.
- Code review (standards and spec axes). Applied: removed the duplicated
  options shape between the two builders (`buildOptions`); renamed
  `validateScenarioConfig` to `collectScenarioConfigErrors`. Not applied:
  - the LF line ending finding, which was wrong (the samples are CRLF);
  - removing the `consumerSettings` documentation object, because the
    ticket asks the sample to document the consumer settings;
  - merging each loader and builder into one call, and duration format
    validation, which would add code for little gain (k6 reports bad
    durations itself);
  - deduplicating the near-identical scenario scripts, because k6 needs
    top-level `options`, `default` and `handleSummary` exports per file.
