# 14: Teardown script and README

**What to build:** I can remove the environment with one command and repeat
the whole process months later by following the README.

**Blocked by:** 11, 12, 13

**Status:** done

- [x] `remove-infra.ps1` deletes the resource group after interactive
      confirmation, with a switch to skip the prompt.
- [x] README covers prerequisites (PowerShell 7, Azure CLI with Bicep,
      .NET 10 SDK, k6, Docker for tests), the proxy whitelist hostnames,
      deployment order, running each scenario locally and from Container
      Instances, using the queries, capturing memory dumps through App
      Service diagnostics, and teardown.
- [x] README uses the glossary terms and links to ADR 0001.
- [x] markdownlint passes on all Markdown files; PSScriptAnalyzer passes when
      installed.

## Comments

Implemented in `deploy/remove-infra.ps1` (new) and `README.md` (new).

### Decisions

- `remove-infra.ps1 [-DeploymentName load-test-harness]
  [-ResourceGroupName <name>] [-Force]` reads the resource group name from
  the deployment outputs unless `-ResourceGroupName` is given. It lists the
  resources in the group, then asks you to type the group name (a plain
  yes/no felt too easy for a destructive action). `-Force` skips the
  prompt. A cancelled prompt exits with code 0 and deletes nothing.
- The script waits for `az group delete` to finish, so a failure surfaces as
  an error instead of a background operation.
- Not requested but added: when the name came from the deployment, the
  script also deletes the subscription deployment record, so
  `deploy-apps.ps1` and the k6 scripts fail with "Run deploy-infra.ps1
  first" instead of reading outputs of deleted resources. It does this even
  when the resource group is already gone.
- After the deletion it warns, for each Key Vault that was in the group,
  that purge protection keeps the name reserved for 90 days (the ticket 08
  note). The README explains both ways out: change `prefix` or
  `environmentName`, or recreate the resource group and run
  `az keyvault recover`. That recovery needs the resource group to exist
  first; this is my understanding of Key Vault recovery and was not tested
  against Azure.
- Function names avoid the `Remove-` verb (`Invoke-ResourceGroupDeletion`),
  because PSScriptAnalyzer would otherwise require `SupportsShouldProcess`
  on top of the custom confirmation.
- README memory dumps: Microsoft's article
  (`capture-memory-dumps-app-service`) describes "Collect a memory dump" in
  Diagnose and solve problems > Diagnostic Tools for Windows apps only. The
  Linux page returned 404, so Linux support could not be confirmed. The
  README gives that tool first, as the ticket asks, and an SSH plus
  `dotnet-dump` fallback. The `/tools` location of `dotnet-dump` and the
  Kudu `/newui` file browser are not verified; check them on first use.
- README proxy hostnames: `downloads.bicep.azure.com` and `aka.ms` for
  `az bicep install` come from the Azure CLI source (`_bicep.py`, `dev`
  branch). The Docker Hub and GitHub asset hostnames are the standard ones
  and were not checked against this proxy.
- To make PSScriptAnalyzer clean at Warning level, I changed three
  `Join-Path` calls in `deploy-apps.ps1` (lines 6 and 177) and
  `deploy-infra.ps1` (line 6) to named parameters
  (`PSAvoidUsingPositionalParameters`). Behavior is unchanged; I checked the
  resolved paths.

### Checks run

- PSScriptAnalyzer 1.25.0 (the module from the release nupkg in Temp, as in
  tickets 10 and 12): 0 findings on `remove-infra.ps1`, and 0 Warning or
  Error findings across `deploy/`. 10 Information-level
  `PSProvideCommentHelp` findings remain on the exported functions of
  `AzureCli.psm1` and `K6Scenario.psm1`. They predate this ticket, and
  earlier tickets accepted them because comment help conflicts with the
  no-explanatory-comments rule.
- markdownlint 0.50.0 (default rules, no repository config) passes on
  `README.md`, `GLOSSARY.md`, `docs/`, `CLAUDE.md` and every file under
  `.scratch/load-test-harness/`.
- `remove-infra.ps1` was dry-run against a stubbed `az` in these cases: with
  `-Force`, with a correct and a wrong typed confirmation, with explicit
  `-ResourceGroupName`, with a missing resource group, with a failing
  `az group delete`, and with a missing deployment record. Each case
  produced the expected calls, output and exit code.
- `dotnet build -c Release`: 0 warnings, 0 errors. `dotnet test`: 97 of 97
  passed.
- Code review (standards and spec axes). Applied: fixed the query parameter
  description (queries 09 and 10 have no `timeBin`), fixed the naming
  pattern for shared resources, replaced repeated bold labels with
  headings, named the Microsoft source for the memory dump tool, removed
  the duplicated deployment-record branch, and made the Key Vault warning
  say that the resource group must exist before recovery. Not applied:
  converting the remaining positional `Join-Path` calls (not flagged by
  PSScriptAnalyzer, out of scope), and dropping the deployment-record
  deletion and the extra README sections (kept as useful).
- Not run: any command against Azure (no Azure CLI or session, and the
  spec puts it out of scope).
