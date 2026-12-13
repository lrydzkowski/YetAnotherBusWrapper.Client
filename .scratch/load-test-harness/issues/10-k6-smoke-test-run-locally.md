# 10: k6 smoke test run locally

**What to build:** A k6 smoke scenario that sends requests to the deployed
Sender API from the local machine, started by one script.

**Blocked by:** 08 (Core Azure infrastructure and app deployment)

**Status:** done

- [x] k6 TypeScript project run natively by k6 with no compile step, laid out
      like the AsyncJobsTemplate load tests: requests module with one function
      per endpoint, typed models, configuration JSON with committed `_sample`
      templates, and a results folder.
- [x] `01-smoke` scenario: 1 request per second for 1 minute, constant
      arrival rate, split between queue and topic endpoints by a configured
      ratio, with count, payload size and send mode from configuration.
- [x] Thresholds: `http_req_failed` below 1% and p95 duration below 500 ms;
      custom trends per endpoint.
- [x] Results: built-in web dashboard HTML export and a JSON summary; no
      remote module imports.
- [x] `run-k6-local.ps1` reads the Sender API hostname from the deployment
      and the API key from Key Vault, then runs a chosen scenario passing
      both as environment variables.
- [x] `k6 inspect` succeeds for the scenario; PSScriptAnalyzer passes when
      installed. Verify native TypeScript support in the k6 version used.

## Comments

### Implementation notes

- Layout: `k6/` holds the k6 project, mirroring the AsyncJobsTemplate load
  tests:
  - `src/requests.ts` has one function per endpoint (`sendQueueMessages`,
    `sendTopicMessages`);
  - `src/models/` holds the typed request, response, target and scenario
    config, plus `test-data.ts`, the config and environment loader (named
    after the prior art);
  - `src/common/` holds the parts tickets 11 and 12 reuse: the
    constant-arrival-rate options builder, the queue/topic split,
    thresholds and the summary writer;
  - `src/01-smoke.ts`, `config/01-smoke.json_sample` and
    `results/.gitkeep`.
  `config/*.json`, `results/*` and `node_modules/` are gitignored.
- Configuration has one JSON file per scenario,
  `config/<scenario>.json`. It sets `rate`, `timeUnit`, `duration`,
  `preAllocatedVUs`, `maxVUs`, `queueRatio`, and a nested `request` object
  (`count`, `payloadSizeBytes`, `mode`) that matches the Sender API body.
  The values are validated when the test starts (same ranges as the Sender
  API), and an invalid file fails with a message listing every error. The
  path is resolved with `import.meta.resolve`, so it doesn't depend on the
  working directory. k6 v2.4.0 warns that plain relative `open()` paths
  will change meaning in the future.
- The queue/topic split is deterministic rather than random. Iteration `i`
  goes to the queue when `floor((i+1)*ratio) > floor(i*ratio)`, so a
  1-minute run follows the ratio exactly.
- Thresholds: `http_req_failed` `rate<0.01` and `http_req_duration`
  `p(95)<500`. Custom trends: `send_queue_messages_duration` and
  `send_topic_messages_duration`. Requests are also tagged with `endpoint`
  and `mode`. Checks confirm a 202, `status: "Sent"`, and that
  `messageIds.length` equals `count`.
- Results: `run-k6-local.ps1` sets `K6_WEB_DASHBOARD=true` and
  `K6_WEB_DASHBOARD_EXPORT=results/<scenario>-<timestamp>-dashboard.html`.
  `handleSummary` writes `results/<scenario>-<timestamp>-summary.json`
  (path from `K6_SUMMARY_JSON_PATH`). Defining `handleSummary` turns off
  k6's console summary, and the jslib `textSummary` is a remote import, so
  `src/common/summary.ts` prints a compact text summary of each metric with
  PASS/FAIL per threshold. k6 skips the dashboard export for very short
  runs ("not enough data"). The script then warns instead of printing a
  missing path.
- Environment variables: `SENDER_API_HOST_NAME` and `SENDER_API_KEY`. The
  script sets them in its process environment for the k6 run only, rather
  than as `-e` arguments, so the key never appears on a command line, and
  restores the previous values afterwards. One addition not requested:
  `SENDER_API_BASE_URL`, an optional full base URL that overrides the
  hostname. Use it to run against a local Sender API or a stub; the script
  never sets it.
- `deploy/run-k6-local.ps1 [-Scenario 01-smoke] [-DeploymentName
  load-test-harness] [-K6Path k6]` does the following:
  - checks the scenario file exists and lists the numbered scenarios if
    not;
  - requires k6 2.4.0 or later, the only version verified;
  - copies `config/<scenario>.json_sample` to `config/<scenario>.json` when
    the config is missing, and says so (a decision so that one script
    starts a fresh clone);
  - reads `senderApiHostName`, `keyVaultName` and `apiKeySecretName` from
    the subscription deployment outputs, and the key with
    `az keyvault secret show`;
  - runs k6 from the `k6/` folder and prints the result paths;
  - throws when k6 exits non-zero (99 means a threshold was crossed).
  Reading the secret needs a Key Vault data role. `deploy-apps.ps1` grants
  Key Vault Secrets Officer to the signed-in user.
- Typechecking only: `k6/package.json` has `typescript`, `@types/k6` 2.4.x
  and `prettier` as dev dependencies, with `npm run typecheck`
  (`tsc --noEmit`) and `npm run format:check`. `.prettierrc` is copied from
  AsyncJobsTemplate (CRLF). k6 runs the `.ts` files directly, so there is
  no build step. ESLint from the prior art was left out to avoid extra
  tooling.

### For ticket 14 (README)

- The local proxy must allow the Sender API host (`*.azurewebsites.net`).
  Local k6 honours `HTTPS_PROXY`.
- k6 v2.4.0 came from `github.com/grafana/k6/releases` (checksum verified
  against the release's checksums file). Installing the typecheck tools
  needs `registry.npmjs.org`.

### Checks run

- k6 v2.4.0 (windows-amd64): native TypeScript confirmed, with no flags or
  compile step. `k6 inspect src/01-smoke.ts` (with the two env vars and
  the sample config) exits 0 and shows `constant-arrival-rate` at 1/1s for
  1m and both thresholds. Without the env vars, and with an invalid
  config, it fails with descriptive errors.
- End-to-end runs against a local Python stub of the Sender API, never
  against Azure:
  - a full 1-minute run made 61 requests (30 queue, 31 topic), passed all
    checks and thresholds, and wrote both the dashboard HTML and the JSON
    summary;
  - `run-k6-local.ps1` was dry-run with a stubbed `az`. A good key passed.
    A wrong key gave 401s, k6 exited 99 and the script threw. An unknown
    scenario was rejected. No API key remained in the environment after
    either run.
- `npm run typecheck` and `prettier --check` pass.
- PSScriptAnalyzer 1.25.0 reports 0 findings on `run-k6-local.ps1`. The
  PowerShell Gallery is blocked by the proxy (403 for
  `www.powershellgallery.com`), so the module was imported from the
  official GitHub release nupkg in a temporary folder and not installed.
  The same run found findings that predate this ticket:
  `PSAvoidUsingPositionalParameters` in `deploy-apps.ps1` (lines 6, 177)
  and `deploy-infra.ps1` (line 6), and `PSProvideCommentHelp` for the four
  exported functions in `AzureCli.psm1`. They were left unchanged as out
  of scope.
- Not run: `dotnet build` and `dotnet test`, because no .NET code changed.
  No k6 run against the deployed Azure Sender API, because the spec puts
  that out of scope and Azure CLI is not installed here.
- Code review (standards and spec axes). Applied:
  - the request fields are nested in the config;
  - `sendModes` is the single source for the `SendMode` type;
  - the threshold constant is no longer exported;
  - the response body is shape-checked before use;
  - the script enforces a minimum k6 version;
  - the env var error hint mentions running from `k6/`.
  Not applied:
  - the `test-data.ts` name, which matches the prior art;
  - merging the two endpoint functions, because the ticket asks for one
    function per endpoint;
  - the `SENDER_API_BASE_URL` override, kept for local runs;
  - mixed `Join-Path` styles, because PSScriptAnalyzer requires named
    parameters for three-segment calls.
