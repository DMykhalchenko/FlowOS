---
paths:
  - "tests/**"
  - "**/*.csproj"
  - "src/Modules/**/Migrations/**"
  - "dev.ps1"
---

# Learned gotchas — tests, build and CI

Trace ID: TRC-PROC-LEARNED-RULES-001

Scoped to tests, projects and migrations on purpose: loaded when a matching file is opened, not in every session. Same entry contract as `learned-gotchas.md` (symptom, cause with the check that proves it, date · who; no duplicate of the core; no host, address or token). The dates are those of the session notes these came from.

## Entries

### A GitHub Actions job summary is not in the run log — read it from the run page
- **Symptom:** «0 files scanned» in the job summary could not be found: `gh run view --log` grepped for `scanned`, `secret`, `files` over three runs and a history-secrets run, eight calls, and no line said it; the repo had no such string either.
- **Cause / check:** what a step appends to `$GITHUB_STEP_SUMMARY` (the «Step timings» table of `scripts/tooling/step-timing.ps1`) is rendered on the run page and is not stdout, so the log never holds it. Open `https://github.com/<owner>/<repo>/actions/runs/<id>` in the browser and read the page text; the table row for the step showed empty counts (#11311).
- 2026-11-24 · Tesseract

### gitleaks' own `--baseline-path` cannot be committed to a public repository
- **Symptom:** a baseline report with `Author`, `Email`, `Message` and `Date` blanked matched nothing — `leaks found: 7` again, exit 3 (#11157).
- **Cause / check:** gitleaks 8.18.4 compares every field of a finding, so a usable baseline carries the author's e-mail and the commit message. Keep a list of fingerprints (`commit:file:rule:line`, already in the history) and compare in the script: `./dev.ps1 history-secrets`; drop one line from `.gitleaks-history-baseline.txt` and the stage must name exactly that finding and exit 1.
- 2026-11-23 · Brushka

### A new `public bool` transition in `Payment.cs` breaks `MembershipGrantCoversEverySettlementEvent` without touching an event
- **Symptom:** Architecture 1501/1502, `EverySettlementEvent_HasARegisteredMembershipGrantHandler` shows `PaymentRefundOwed` in the expected list after `MarkPosChargeCompletedAfterFailure` went from `void` to `bool` (#11263).
- **Cause / check:** the guard splits the file on `\n    public void `, so a `public bool` method is not a split point and its body (with its `PaymentRefundOwed`) is read as part of the previous settlement method. Keep a new Payment transition `void` (the monobank/LiqPay mirrors are `bool` only because their handlers use the result); run the WHOLE Architecture project after any edit of `Payment.cs`.
- 2026-11-23 · Tesseract

### A new release flag is four places, not one — `main` went red twice for it
- **Symptom:** after #11184 (`Release.Account.SpaceContactSharing`) CI failed `ReleaseFlagOpsListTests.MirrorEqualsDeclaredFlagNames`, then flowos-ops CI failed `ReleaseFlagPassthroughGuardTests` (`stand: "prod"`); the flag table row and `appsettings.Staging.json` were done, and neither failure shows in a local Component/Architecture run.
- **Cause / check:** the flag must also be in `tests/Unit/FlowOS.Tests.Unit.BuildingBlocks.Application/ops-release-flags.txt`, flowos-ops `deploy/flowos/release-flags.txt`, and forwarded as `Release__<Area>__<Name>: ${…:-<default>}` in flowos-ops `deploy/flowos/{staging,prod,demo}/compose.yaml`. Before the PR: `dotnet test tests/Unit/FlowOS.Tests.Unit.BuildingBlocks.Application --filter FullyQualifiedName~ReleaseFlag` with the flowos-ops checkout beside it — the guards read ITS WORKING TREE, so put it on a branch that has ops `main` and your lines (a peer's flag merged only on one side fails `MirrorEquals…` until both land; the checkout is shared, restore its branch after) — and open the ops PR in the same turn (`flowos pr open --repo <FlowOS> --pr-repo <flowos-ops> --branch <head> --issue N --relates`, then `flowos pr body`).
- 2026-11-22 · Tesseract

### A Component test cannot build a started slot, and has no `Microsoft.Extensions.Time.Testing`
- **Symptom:** `ScheduleSlot.Create` throws `schedule.slot_start_in_past` for a «class that has started» test (#7486 8b); `CS0234` on `using Microsoft.Extensions.Time.Testing;` (`time-and-clocks.md` tells you to write that `using`; it is wrong in `tests/Component`).
- **Cause / check:** `ScheduleSlot.Create` reads the REAL clock, so build the slot far ahead (year 2100) and move the code under test's own `TimeProvider` past its start; a started slot cannot be made in the past. `grep -rn "FakeTimeProvider" tests/Component` shows the private clock class the tests declare (`ClassMoneyTests.cs`).
- 2026-11-20 · Brushka

### Local green is not CI's build — three gaps
- **Symptom:** CI red at **build** or **format** on a solution that built locally: `CA5394` / `RCS1075` after a plain build said `0 Warning(s)`; `xUnit2029` (`Assert.Empty(x.Where(p))` → `Assert.DoesNotContain(x, p)`); `CS4014` after a test turned `async Task` (each un-awaited `cut.InvokeAsync(...)`); `NU1903`; `error WHITESPACE` on a one-line multi-property initialiser.
- **Cause / check:** (1) an incremental strict build skips a project compiled without the flag — `dotnet build FlowOS.sln -c Debug --no-incremental -p:FlowOsStrictWarnings=true` (~3 min), read the `Warning(s)` line; a cached 0/0 is no measurement. `dotnet test` has no `--no-incremental` (MSB1001, nothing runs, exit 1 reads like a failure): build first, then `dotnet test <proj> --no-build` (2026-11-24 · Tesseract). (2) CI is warnings-as-errors: `dotnet build <proj> -warnaserror`, or `FlowOS.sln -c Release -p:NuGetAudit=false` (the `SSH.NET` advisory is an error locally, a warning in CI); the failing `error <ID>` is in `flowos pipeline status <run>`; after turning a test `async`, re-read the whole body. (3) pre-commit runs `dotnet format whitespace --folder` on staged files, CI `--verify-no-changes` with style and analyzers on the solution: one property per line.
- 2026-08-13 … 2026-10-17 · Tesseract

### A contract change breaks test code the Web build never compiles — grep the tests first
- **Symptom:** `FlowOS.Web.csproj` and Architecture green, CI red: (1) a test builds a changed record/DTO positionally; (2) an integration class with its own `ServiceCollection` fails «Unable to resolve service for type …» after a handler gained a dependency (`ErasePersonHandler`, #7450); (3) `main` red on five tests after a new exception subclass or default interface method (#10505/#10508); (4) `main` red on two `tests/Component` guards that read a stylesheet as TEXT after a rule moved from `@media (min-width: 1024px)` to `@container wizhost (min-width: 1164px)` (#11304 → #11305). For (4) grep the OLD query and selector in `tests` before the PR and run the WHOLE Component project, not a filter.
- **Cause / check:** the host project does not compile `tests/**`, and a hand-built DI names dependencies where the compiler cannot see them. `grep -rn "new TypeName" src tests`; `git grep -n "AddScoped<TheHandler>" -- tests` and `new TheHandler(`, then the WHOLE integration project, not a filter. A new exception subclass breaks every `Assert.Throws<Base>` (grep `Throws.*<BaseType>` in ALL test projects; the strict build also wants the three standard constructors, RCS1194); a new default interface method makes an NSubstitute double answer empty — stub what the code now calls. Before `issue finish`: the grep, the strict non-incremental SOLUTION build, the Architecture project.
- 2026-07-08 … 2026-11-16 · Tesseract

### A test run's COUNT is the tell — stale assembly, stale compile list, aborted host
- **Symptom:** `CS0117` for a member that exists and just compiled; «21/21 passed» with new tests reported as included and not run; the strict Architecture run printed `Passed: 974` (earlier 302) and `Test Run Aborted … Test host process crashed`, which read as a pass would leave 506 tests unrun.
- **Cause / check:** the test project copies the Web assembly into its output and can keep an older one — compare the two DLLs' mtimes, then `dotnet clean` the test project (a rebuild is not enough); MSBuild lists Compile items when the project starts, so a file saved after that is missing. The host also dies mid-run on this machine. Read `Total:` against the known baseline (Architecture 1480 on 2026-11-21) and re-run the project alone; no `Passed!` / `Failed!` line, or an aborted one, is no measurement.
- 2026-08-13 … 2026-11-21 · Tesseract (aborted host: 11-20 and 11-21)

### Component tests render the EN copy, not the Ukrainian one
- **Symptom:** 16 of 30 new tests failed with «expected «більше не продається», got "This membership is no longer on sale."»; the page was right.
- **Cause / check:** `FlowOSTestContext` sets no culture, so `IStringLocalizer` falls back to the neutral `.resx`. Assert the English value (dates too: `28 August`) and add the uk copy to `.uk.resx` for the product; a failure message holding the right sentence in the wrong language is this, not a missing key.
- 2026-08-12 · Tesseract

### A data/config file edit has a test blast radius the diff does not show
- **Symptom:** suites picked from the diff were green; review found an integration test asserting `EntryCount == 0` on the premise the changed key was unpriced (`config/trust/weights.neutral-v1.json`, #2743).
- **Cause / check:** a file copied into other projects by `<Content Include … CopyToOutputDirectory>` has no reference edge. `grep -rn "<file>" --include=*.csproj` lists the projects that copy it; then grep the OLD semantics (`Withholds`, `EntryCount == 0`), not the filename.
- 2026-09-04 · Tesseract

### A mutation control can lie four ways
- **Symptom:** five guards looked mutation-proven and four had measured nothing; a restored Python hook still failed; a mutation that did not compile read as a pass; an uncommitted fix vanished (twice).
- **Cause / check:** (1) `git checkout -- <file>` restores to HEAD and wipes an UNCOMMITTED fix — restore from a copy you made first; the unmutated control at the end failing is the tell. (2) A same-second, same-size restore leaves `__pycache__` valid (1 s mtime granularity): delete it between runs. (3) A red run from an edit that does not compile proves nothing — build first; under the strict build an unreachable `throw;` is `CS0162`, so mutate to a compile-clean form (`if (false && …)`, a returned constant). (4) No `Passed!` / `Failed!` line measured nothing: read the summary from a log file, not a pipe.
- 2026-09-05 … 2026-11-21 · Tesseract

### `ids.Contains(s.TenantId.Value)` on a converted nullable `TenantId` throws only against Postgres
- **Symptom:** compiles, passes every fake-repository test, fails with «Expression of type TenantId cannot be used for parameter of type Nullable<TenantId>».
- **Cause / check:** only a `RequiresContainer` test translates the expression. Keep the DB filter to status/time/format and apply the tenant set after `ToListAsync`; add a real-database test for every new repository query.
- 2026-11-14 · Tesseract

### `''` collides in a unique index where `NULL` does not
- **Symptom:** an optional key relaxed from «must not be blank» to «may be empty» would put every row that omits it in one dedup slot (#4009, notifications).
- **Cause / check:** Postgres treats two `NULL`s as distinct and two `''` as equal. Ask which one the optional key is stored as before relaxing a validation; a unique index over a nullable column needs `NULLS NOT DISTINCT` on purpose, not by accident.
- 2026-09-05 · Tesseract

### Before deleting something as «dead», grep `tests/` as well as `src/`
- **Symptom:** two CSS selectors with zero markup references were deleted; an architecture guard that reads `app.css` as text failed in CI (#4255).
- **Cause / check:** a test that reads a file by path depends on it with no `using`. Grep tests in the same sweep; after a deletion, check that the protection, not only the assertion, moved.
- 2026-09-04 · Tesseract

### `dotnet ef migrations add` drops the SPDX line of the snapshot and puts a BOM in the file
- **Symptom:** `LicenseHeaderBoundaryGuardTests` (LIC-002) red on `main` after a PR that added a migration; `format` complains `CHARSET`.
- **Cause / check:** the regenerated `<Module>DbContextModelSnapshot.cs` has no SPDX identifier and a UTF-8 BOM; the new migration and its Designer need `// SPDX-License-Identifier: Apache-2.0` too (Designer: `// <auto-generated />` first, SPDX second). Run `pwsh ./scripts/tooling/license-headers.ps1` right after `migrations add`, then the Architecture project. A migration for an xmin row version is emptied by hand (`AddColumn xmin` would fail).
- 2026-11-01 · Tesseract
