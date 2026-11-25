---
paths:
  - "tests/**"
  - "**/*.csproj"
  - "src/Modules/**/Migrations/**"
  - "dev.ps1"
---

# Learned gotchas — tests, build and CI

Trace ID: TRC-PROC-LEARNED-RULES-001

Scoped to tests, projects and migrations: loaded when a matching file is opened. Same entry contract as `learned-gotchas.md` (symptom, cause with the check that proves it, date · who; no host, address or token).

## Entries

### Two integration tests on the shared `OutboxFixture` database collide on a slug; a new member on a public read model needs two review lists
- **Symptom:** `PractitionerGalleryOrderPersistenceTests` red with `23505 ix_practitioner_profiles_slug` once a second test created `PractitionerProfile.Create(actorId, "Olena")`; a new member on `PublicPractitionerProfileDto` failed `AStudentFacingReadModel_HasExactlyTheMembersItWasReviewedWith` (Architecture) and `TheModel_HasNoMemberForAStudent` (Component) on a green build (#11406).
- **Check:** the slug comes from the display name: `$"Focus {Guid.NewGuid():N}"`; a new public-DTO member goes, with its reason, into `Allowed` of `StudentFacingReadModelsCarryNoOtherPersonGuardTests` and the member array of `SocialCardRendererTests`.
- 2026-11-25 · Brushka

### A GitHub Actions job summary is not in the run log — read it from the run page
- **Symptom / check:** «0 files scanned» was in no `gh run view --log`: what a step appends to `$GITHUB_STEP_SUMMARY` is rendered on `https://github.com/<owner>/<repo>/actions/runs/<id>`, not on stdout (#11311).
- 2026-11-24 · Tesseract

### gitleaks' own `--baseline-path` cannot be committed to a public repository
- **Symptom / check:** a baseline with `Author`, `Email`, `Message` and `Date` blanked matched nothing (`leaks found: 7`, exit 3): gitleaks 8.18.4 compares every field, so a usable baseline carries the author's e-mail. Keep fingerprints (`commit:file:rule:line`) and compare in the script (`./dev.ps1 history-secrets`); dropping a line from `.gitleaks-history-baseline.txt` must make the stage name exactly that finding (#11157).
- 2026-11-23 · Brushka

### A new `public bool` transition in `Payment.cs` breaks `MembershipGrantCoversEverySettlementEvent` without touching an event
- **Symptom / check:** Architecture 1501/1502, `EverySettlementEvent_HasARegisteredMembershipGrantHandler` lists `PaymentRefundOwed` after a method went from `void` to `bool` (#11263): the guard splits the file on `\n    public void `, so a `public bool` body reads as part of the previous settlement method. Keep a Payment transition `void`; run the WHOLE Architecture project after any edit of `Payment.cs`.
- 2026-11-23 · Tesseract

### A new release flag is four places, not one — `main` went red twice for it
- **Symptom:** after #11184 CI failed `ReleaseFlagOpsListTests.MirrorEqualsDeclaredFlagNames`, then flowos-ops CI failed `ReleaseFlagPassthroughGuardTests`; the table row and `appsettings.Staging.json` were done.
- **Cause / check:** the flag is also in `tests/Unit/FlowOS.Tests.Unit.BuildingBlocks.Application/ops-release-flags.txt`, flowos-ops `deploy/flowos/release-flags.txt`, and forwarded as `Release__<Area>__<Name>: ${…:-<default>}` in flowos-ops `deploy/flowos/{staging,prod,demo}/compose.yaml`. Run the `ReleaseFlag` tests of `tests/Unit/FlowOS.Tests.Unit.BuildingBlocks.Application` with the flowos-ops checkout beside it (the guards read its working tree) and open the ops PR in the same turn (`flowos pr open --pr-repo <flowos-ops> --branch <head> --issue N --relates`).
- 2026-11-22 · Tesseract

### A Component test cannot build a started slot, and has no `Microsoft.Extensions.Time.Testing`
- **Symptom / check:** `ScheduleSlot.Create` throws `schedule.slot_start_in_past` for a «class that has started» test (it reads the REAL clock: build the slot in year 2100 and move the code under test's own `TimeProvider` past its start); `CS0234` on `using Microsoft.Extensions.Time.Testing;` (`time-and-clocks.md` says to write it; wrong in `tests/Component` — declare a small clock class, `grep -rn FakeTimeProvider tests/Component`).
- 2026-11-20 · Brushka

### Local green is not CI's build — four gaps
- **Symptom:** CI red at **build** or **format** on a solution that built locally: `CA5394` / `RCS1075` after a plain build said `0 Warning(s)`; `xUnit2029` / `xUnit2012` (`Assert.Empty(x.Where(p))` → `Assert.DoesNotContain`); `CS4014`; `error WHITESPACE`; `WallClockReadGuardTests` TIME-004 after a test file lost its `UtcNow` reads.
- **Cause / check:** (1) an incremental strict build skips a project compiled without the flag: `dotnet build FlowOS.sln -c Debug --no-incremental -p:FlowOsStrictWarnings=true` (CI's run, not the local floor); `dotnet test` has no `--no-incremental`: build, then `--no-build`. (2) the failing `error <ID>` is in `flowos pipeline status <run>`. (3) pre-commit runs `dotnet format whitespace` on staged files, CI `--verify-no-changes` with analyzers: one property per line. (4) the clock baseline only shrinks: `FLOWOS_UPDATE_CLOCK_BASELINE=1 dotnet test tests/Architecture/FlowOS.Tests.Architecture --filter WallClockRead`, commit the changed line.
- 2026-08-13 … 2026-11-25 · Tesseract, Brushka

### A change breaks test code the Web build never compiles — grep `tests/` for the OLD thing
- **Symptom:** Web and Architecture green, CI red: a test builds a changed record/DTO positionally; a hand-built `ServiceCollection` fails «Unable to resolve service …» after a handler gained a dependency (#7450); a new exception subclass or default interface method (#10505); a guard reading a stylesheet as TEXT after a rule moved to `@container …` (#11304); a `config/**` JSON copied by `<Content Include>` (#2743); a new repository-interface member needs the TestKit fake and every NSubstitute setup (#11381).
- **Cause / check:** the host project does not compile `tests/**`, a hand-built DI names dependencies the compiler cannot see, and a test that reads a file by path or copy has no `using` edge. Grep tests for the old query, selector, key, `new TypeName`, `AddScoped<TheHandler>`, `Throws.*<BaseType>` (ALL test projects; strict wants the three standard exception constructors, RCS1194); `grep -rn "<file>" --include=*.csproj` lists projects copying a file. The strict SOLUTION build and whole projects are CI's; the grep is yours, before the push.
- 2026-07-08 … 2026-11-25 · Tesseract, Brushka

### A test run's COUNT is the tell — stale assembly, stale compile list, aborted host
- **Symptom:** `CS0117` for a member that just compiled; «21/21 passed» with new tests counted as run and not; a strict Architecture run printed `Passed: 974` (earlier 302) with `Test Run Aborted … Test host process crashed`.
- **Cause / check:** the test project can keep an older copy of the Web assembly (compare the DLLs' mtimes, `dotnet clean` it); MSBuild lists Compile items when the project starts, so a file saved after is missing; the host also dies mid-run. Read `Total:` against the baseline (Architecture 1540 on 2026-11-25) and re-run alone; no `Passed!` / `Failed!` line is no measurement. An edit AFTER the last green run (a stylesheet too) is not covered by it; switching branch while a background build or test runs changes the sources under it, so wait or discard that result.
- 2026-08-13 … 2026-11-25 · Tesseract, Brushka

### Component tests render the EN copy, not the Ukrainian one
- **Symptom / check:** 16 of 30 new tests failed with «expected «більше не продається», got "This membership is no longer on sale."»: `FlowOSTestContext` sets no culture, so `IStringLocalizer` falls back to the neutral `.resx`. Assert the English value (dates too) and add the uk copy to `.uk.resx`; to assert Ukrainian text (plural forms) set `CultureInfo.CurrentUICulture = new CultureInfo("uk")` in a try/finally that restores it (`StudioPlansSheetTests`).
- 2026-08-12 · Tesseract

### A mutation control can lie four ways
- **Symptom:** four of five mutation-proven guards had measured nothing; a mutation that did not compile read as a pass; an uncommitted fix vanished (twice).
- **Check:** (1) `git checkout -- <file>` wipes an UNCOMMITTED fix: restore from a copy; the unmutated control failing at the end is the tell. (2) A same-second, same-size restore leaves `__pycache__` valid: delete it between runs. (3) A red run from an edit that does not compile proves nothing: build first (mutate an unreachable `throw;` to `if (false && …)`). (4) No `Passed!` / `Failed!` line is no measurement: read a log file, not a pipe.
- 2026-09-05 … 2026-11-21 · Tesseract

### `ids.Contains(s.TenantId.Value)` on a converted nullable `TenantId` throws only against Postgres
- **Symptom / check:** compiles, passes every fake-repository test, fails with «Expression of type TenantId cannot be used for parameter of type Nullable<TenantId>» — only a `RequiresContainer` test translates it. Filter by status/time/format in the DB and apply the tenant set after `ToListAsync`; add a real-database test for every new repository query (a list query also does not load a page's `Blocks` unless it `Include`s them: `ContentPageBlocksIncludeTests`, a fresh `DbContext`).
- 2026-11-14 · Tesseract, Brushka

### `dotnet ef migrations add` drops the SPDX line of the snapshot and puts a BOM in the file
- **Symptom / check:** `LicenseHeaderBoundaryGuardTests` (LIC-002) red on `main` after a migration; `format` says `CHARSET`: the regenerated `<Module>DbContextModelSnapshot.cs` has no SPDX identifier and a UTF-8 BOM, — the migration and its Designer need `// SPDX-License-Identifier: Apache-2.0` (Designer: `// <auto-generated />` first). Run `pwsh ./scripts/tooling/license-headers.ps1` right after `migrations add`, then the Architecture project.
- 2026-11-01 · Tesseract

### NSubstitute throws `AmbiguousArgumentsException` when a matcher and a raw value share a type
- **Symptom:** `x.Find(Arg.Any<PlatformActorId>(), Student, …).Returns(…)` → «more than one argument of type PlatformActorId»; red before any assertion.
- **Check:** `Arg.Any<T>()` for every argument of that type and read the real one back with `call.ArgAt<T>(i)` inside `Returns`.
- 2026-11-25 · Tesseract
