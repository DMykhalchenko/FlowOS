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

### Two integration tests on the shared `OutboxFixture` database collide on a profile's slug; a new member on a public read model needs two review lists
- **Symptom:** `PractitionerGalleryOrderPersistenceTests` red with `23505 ix_practitioner_profiles_slug` the moment a second test in the class created `PractitionerProfile.Create(actorId, "Olena")` (#11406); and after `CoverFocusX/Y` went onto `PublicPractitionerProfileDto` and `SocialCardModel`, Architecture `AStudentFacingReadModel_HasExactlyTheMembersItWasReviewedWith` and Component `TheModel_HasNoMemberForAStudent` failed, with a green build.
- **Cause / check:** the slug comes from the display name and the fixture's database is shared by the class: give a new test `$"Focus {Guid.NewGuid():N}"`. A member added to a public DTO or the card model must also be added, with its reason, to the `Allowed` list of `StudentFacingReadModelsCarryNoOtherPersonGuardTests` and the member array of `SocialCardRendererTests`; run the WHOLE Architecture and Component projects, not a filter.
- 2026-11-25 · Brushka

### A GitHub Actions job summary is not in the run log — read it from the run page
- **Symptom:** «0 files scanned» in a job summary was not found by eight `gh run view --log` greps; the repo had no such string.
- **Cause / check:** what a step appends to `$GITHUB_STEP_SUMMARY` (the «Step timings» table of `scripts/tooling/step-timing.ps1`) is rendered on the run page, not on stdout. Open `https://github.com/<owner>/<repo>/actions/runs/<id>` and read the page text (#11311).
- 2026-11-24 · Tesseract

### gitleaks' own `--baseline-path` cannot be committed to a public repository
- **Symptom:** a baseline with `Author`, `Email`, `Message` and `Date` blanked matched nothing — `leaks found: 7`, exit 3 (#11157).
- **Cause / check:** gitleaks 8.18.4 compares every field of a finding, so a usable baseline carries the author's e-mail and message. Keep fingerprints (`commit:file:rule:line`) and compare in the script: `./dev.ps1 history-secrets`; drop one line from `.gitleaks-history-baseline.txt` and the stage must name exactly that finding and exit 1.
- 2026-11-23 · Brushka

### A new `public bool` transition in `Payment.cs` breaks `MembershipGrantCoversEverySettlementEvent` without touching an event
- **Symptom:** Architecture 1501/1502, `EverySettlementEvent_HasARegisteredMembershipGrantHandler` lists `PaymentRefundOwed` after `MarkPosChargeCompletedAfterFailure` went from `void` to `bool` (#11263).
- **Cause / check:** the guard splits the file on `\n    public void `, so a `public bool` method is not a split point and its body is read as part of the previous settlement method. Keep a new Payment transition `void`; run the WHOLE Architecture project after any edit of `Payment.cs`.
- 2026-11-23 · Tesseract

### A new release flag is four places, not one — `main` went red twice for it
- **Symptom:** after #11184 CI failed `ReleaseFlagOpsListTests.MirrorEqualsDeclaredFlagNames`, then flowos-ops CI failed `ReleaseFlagPassthroughGuardTests`; the flag table row and `appsettings.Staging.json` were done, and no local Component/Architecture run shows either.
- **Cause / check:** the flag must also be in `tests/Unit/FlowOS.Tests.Unit.BuildingBlocks.Application/ops-release-flags.txt`, flowos-ops `deploy/flowos/release-flags.txt`, and forwarded as `Release__<Area>__<Name>: ${…:-<default>}` in flowos-ops `deploy/flowos/{staging,prod,demo}/compose.yaml`. Before the PR run `dotnet test tests/Unit/FlowOS.Tests.Unit.BuildingBlocks.Application --filter FullyQualifiedName~ReleaseFlag` with the flowos-ops checkout beside it — the guards read ITS WORKING TREE (a branch with ops `main` and your lines; restore the shared checkout's branch after) — and open the ops PR in the same turn (`flowos pr open --pr-repo <flowos-ops> --branch <head> --issue N --relates`).
- 2026-11-22 · Tesseract

### A Component test cannot build a started slot, and has no `Microsoft.Extensions.Time.Testing`
- **Symptom:** `ScheduleSlot.Create` throws `schedule.slot_start_in_past` for a «class that has started» test; `CS0234` on `using Microsoft.Extensions.Time.Testing;` (`time-and-clocks.md` says to write it; wrong in `tests/Component`).
- **Cause / check:** `ScheduleSlot.Create` reads the REAL clock: build the slot far ahead (year 2100) and move the code under test's own `TimeProvider` past its start. The tests declare their own clock class (`grep -rn FakeTimeProvider tests/Component`).
- 2026-11-20 · Brushka

### Local green is not CI's build — three gaps
- **Symptom:** CI red at **build** or **format** on a solution that built locally: `CA5394` / `RCS1075` after a plain build said `0 Warning(s)`; `xUnit2029` (`Assert.Empty(x.Where(p))` → `Assert.DoesNotContain(x, p)`); `CS4014` after a test turned `async Task`; `NU1903`; `error WHITESPACE` on a one-line multi-property initialiser.
- **Cause / check:** (1) an incremental strict build skips a project compiled without the flag — `dotnet build FlowOS.sln -c Debug --no-incremental -p:FlowOsStrictWarnings=true`, read the `Warning(s)` line. `dotnet test` has no `--no-incremental` (MSB1001, nothing runs, exit 1 reads like a failure): build first, then `dotnet test <proj> --no-build`. (2) CI is warnings-as-errors: `dotnet build <proj> -warnaserror`, or `FlowOS.sln -c Release -p:NuGetAudit=false`; the failing `error <ID>` is in `flowos pipeline status <run>`; after turning a test `async`, re-read the whole body. (3) pre-commit runs `dotnet format whitespace --folder` on staged files, CI `--verify-no-changes` with style and analyzers on the solution: one property per line.
- 2026-08-13 … 2026-11-24 · Tesseract

### A change breaks test code the Web build never compiles — grep `tests/` for the OLD thing, run the WHOLE project
- **Symptom:** `FlowOS.Web.csproj` and Architecture green, CI red: (1) a test builds a changed record/DTO positionally; (2) an integration class with its own `ServiceCollection` fails «Unable to resolve service for type …» after a handler gained a dependency (#7450); (3) `main` red on five tests after a new exception subclass or default interface method (#10505/#10508); (4) two `tests/Component` guards that read a stylesheet as TEXT failed after a rule moved from `@media (min-width: 1024px)` to `@container …` (#11304 → #11305); (5) two CSS selectors with no markup reference were deleted and a guard reading `app.css` as text failed (#4255); (6) a changed `config/**` JSON copied into other projects by `<Content Include>` broke an integration test asserting `EntryCount == 0` (#2743).
- **Cause / check:** the host project does not compile `tests/**`, a hand-built DI names dependencies where the compiler cannot see them, and a test that reads a file by path or by copy depends on it with no `using`/reference edge. Grep tests for the old query, selector, key or `new TypeName` / `AddScoped<TheHandler>` (also `Throws.*<BaseType>` in ALL test projects; the strict build wants the three standard constructors, RCS1194; a new default interface method makes an NSubstitute double answer empty); `grep -rn "<file>" --include=*.csproj` lists projects that copy a file — then grep the OLD semantics, not the filename. Before `issue finish`: the grep, the strict SOLUTION build, the Architecture and the whole Component/integration project, not a filter.
- 2026-07-08 … 2026-11-16 · Tesseract

### A test run's COUNT is the tell — stale assembly, stale compile list, aborted host
- **Symptom:** `CS0117` for a member that just compiled; «21/21 passed» with new tests counted as run and not; a strict Architecture run printed `Passed: 974` (earlier 302) with `Test Run Aborted … Test host process crashed`.
- **Cause / check:** the test project copies the Web assembly into its output and can keep an older one — compare the two DLLs' mtimes, then `dotnet clean` the test project; MSBuild lists Compile items when the project starts, so a file saved after that is missing. The host also dies mid-run on this machine. Read `Total:` against the known baseline (Architecture 1521 on 2026-11-24) and re-run the project alone; no `Passed!` / `Failed!` line, or an aborted one, is no measurement.
- 2026-08-13 … 2026-11-24 · Tesseract

### Component tests render the EN copy, not the Ukrainian one
- **Symptom:** 16 of 30 new tests failed with «expected «більше не продається», got "This membership is no longer on sale."»; the page was right.
- **Cause / check:** `FlowOSTestContext` sets no culture, so `IStringLocalizer` falls back to the neutral `.resx`. Assert the English value (dates too) and add the uk copy to `.uk.resx`; the right sentence in the wrong language in a failure message is this, not a missing key.
- 2026-08-12 · Tesseract

### A mutation control can lie four ways
- **Symptom:** five guards looked mutation-proven and four had measured nothing; a mutation that did not compile read as a pass; an uncommitted fix vanished (twice).
- **Cause / check:** (1) `git checkout -- <file>` restores to HEAD and wipes an UNCOMMITTED fix — restore from a copy; the unmutated control at the end failing is the tell. (2) A same-second, same-size restore leaves `__pycache__` valid: delete it between runs. (3) A red run from an edit that does not compile proves nothing — build first; under the strict build an unreachable `throw;` is `CS0162`, so mutate to a compile-clean form (`if (false && …)`). (4) No `Passed!` / `Failed!` line measured nothing: read the summary from a log file, not a pipe.
- 2026-09-05 … 2026-11-21 · Tesseract

### `ids.Contains(s.TenantId.Value)` on a converted nullable `TenantId` throws only against Postgres
- **Symptom:** compiles, passes every fake-repository test, fails with «Expression of type TenantId cannot be used for parameter of type Nullable<TenantId>».
- **Cause / check:** only a `RequiresContainer` test translates the expression. Keep the DB filter to status/time/format, apply the tenant set after `ToListAsync`, and add a real-database test for every new repository query.
- 2026-11-14 · Tesseract

### `dotnet ef migrations add` drops the SPDX line of the snapshot and puts a BOM in the file
- **Symptom:** `LicenseHeaderBoundaryGuardTests` (LIC-002) red on `main` after a PR with a migration; `format` complains `CHARSET`.
- **Cause / check:** the regenerated `<Module>DbContextModelSnapshot.cs` has no SPDX identifier and a UTF-8 BOM; the new migration and its Designer need `// SPDX-License-Identifier: Apache-2.0` too (Designer: `// <auto-generated />` first, SPDX second). Run `pwsh ./scripts/tooling/license-headers.ps1` right after `migrations add`, then the Architecture project. A migration for an xmin row version is emptied by hand.
- 2026-11-01 · Tesseract
