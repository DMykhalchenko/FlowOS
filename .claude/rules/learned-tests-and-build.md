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

### A Component test cannot use `Microsoft.Extensions.Time.Testing`, and a past-dated slot cannot be created
- **Symptom:** `CS0234: 'Time' does not exist in the namespace 'Microsoft.Extensions'` on `using Microsoft.Extensions.Time.Testing;`, as `time-and-clocks.md` tells you to write; and `ScheduleSlot.Create` throwing `schedule.slot_start_in_past` for a «class that has started» test (#7486 8b).
- **Cause / check:** `tests/Component` does not reference that package — its tests declare a private `FakeTimeProvider`/clock class (`ClassMoneyTests.cs`); `grep -rn "FakeTimeProvider" tests/Component`. `ScheduleSlot.Create` reads the REAL clock, so build the slot far ahead (year 2100) and move the code under test's own `TimeProvider` past its start; a started slot made by the aggregate cannot be built in the past.
- 2026-11-20 · Brushka

### A build or test run can measure the OLD code — three tells
- **Symptom:** a strict build printed `0 Warning(s)` and CI then failed on `CA5394` / `RCS1075`; `CS0117` for a member that exists in the source and just compiled; «21/21 passed» with the new tests not among them.
- **Cause / check:** (1) an incremental strict build skips a project already compiled without the flag, so strict-only analyzers stay invisible: `dotnet build FlowOS.sln -c Debug --no-incremental -p:FlowOsStrictWarnings=true` (about 3 min), read the `Warning(s)` line. (2) A test project copies the Web assembly into its output and can keep an older one: compare the mtimes of the two DLLs, then `dotnet clean` the test project (a rebuild is not enough). (3) MSBuild enumerates Compile items when the project starts, so a dll newer than a saved file can still lack it: the test COUNT against the known baseline is the only tell, and no `Passed!` / `Failed!` line means nothing was measured.
- 2026-10-17 · Tesseract; 2026-08-13 · Tesseract; 2026-09-05 · Tesseract

### A green local run is weaker than CI at three gates: analyzers, `async`, `format`
- **Symptom:** CI red on a solution that built locally — at **build** with `xUnit2029` (`Assert.Empty(x.Where(p))` → `Assert.DoesNotContain(x, p)`), `CS4014` after a test became `async Task` (every un-awaited `cut.InvokeAsync(...)` that was harmless in a `void` method is now an error) or `NU1903`; at **format** with `error WHITESPACE` on a new file that passed the hook (ten, a multi-property initialiser on one line; flowos-ops: a new test file).
- **Cause / check:** CI builds with warnings as errors (the failing `error <ID>` line is in `flowos pipeline status <run>`) and runs `dotnet format … --verify-no-changes` over the solution, where the hook formats only staged files with `--folder`. Reproduce with `dotnet build <proj> -warnaserror` or `FlowOS.sln -c Release -p:NuGetAudit=false` (the `SSH.NET` advisory is an error locally, a warning in CI); after turning a test `async`, re-read the whole body; write initialisers one property per line; before the PR run `dotnet format whitespace <solution> --verify-no-changes` and read ITS exit code — `| tail` shows tail's.
- 2026-08-13 · Tesseract; 2026-09-06 · Tesseract; 2026-11-21 · Brushka (flowos-ops)

### A handler's new constructor dependency compiles and then fails in a test that builds its own DI
- **Symptom:** strict build and every suite run were green; an integration class failed with «Unable to resolve service for type …» (`ErasePersonHandler`, #7450).
- **Cause / check:** a test that assembles a `ServiceCollection` by hand names the handler's dependencies, and the compiler cannot see it. `git grep -n "AddScoped<TheHandler>" -- tests` and `new TheHandler(`; fix each, then run the WHOLE integration project that hosts it, not a filter.
- 2026-10-17 · Tesseract

### A shared record/DTO signature change breaks test projects the Web build never compiles
- **Symptom:** `FlowOS.Web.csproj` built and the architecture suite passed; CI failed at the build step because a test constructs the DTO positionally.
- **Cause / check:** the host project does not compile `tests/**`. `grep -rn "new TypeName" src tests`, then build the solution or at least the Component project. A positional parameter cannot default to `[]`, so every construction site is edited.
- 2026-07-08 · Tesseract

### A changed contract breaks tests that assert the old shape — grep the tests first
- **Symptom:** `main` red on five tests in three groups after a change that built clean (#10505/#10508).
- **Cause / check:** (1) a new exception subclass breaks every `Assert.Throws<Base>` (exact type) — grep `Throws.*<BaseType>` in ALL test projects; the strict build also demands the three standard constructors (RCS1194). (2) A new default interface method on a repository: an NSubstitute double answers it with an empty value, so stub the method the code now calls. Before `issue finish`: grep the tests for the changed type or method, strict non-incremental solution build, Architecture project.
- 2026-11-16 · Tesseract

### Component tests render the EN copy, not the Ukrainian one
- **Symptom:** 16 of 30 new tests failed with «expected «більше не продається», got "This membership is no longer on sale."»; the page was right.
- **Cause / check:** `FlowOSTestContext` sets no culture, so `IStringLocalizer` falls back to the neutral `.resx`. Assert the English value (dates too: `28 August`) and add the uk copy to `.uk.resx` for the product; the right sentence in the wrong language is this, not a missing key.
- 2026-08-12 · Tesseract

### A data/config file edit has a test blast radius the diff does not show
- **Symptom:** the suites picked from the diff were green; code review found an integration test asserting `EntryCount == 0` on the premise the changed key was unpriced (`config/trust/weights.neutral-v1.json`, #2743).
- **Cause / check:** a file copied into other projects by `<Content Include … CopyToOutputDirectory>` has no reference edge. `grep -rn "<file>" --include=*.csproj` lists the projects that copy it; then grep the OLD semantics (`Withholds`, `EntryCount == 0`), not the filename.
- 2026-09-04 · Tesseract

### A mutation control can lie three ways
- **Symptom:** five guards looked mutation-proven and four had measured nothing; a restored Python hook still failed; a mutation that did not compile read as a pass.
- **Cause / check:** (1) `git checkout -- <file>` restores to HEAD and wipes an UNCOMMITTED fix, so later runs test the unfixed file — the unmutated control at the end failing is the tell. (2) A same-second, same-size restore leaves `__pycache__` valid (mtime has 1 s granularity): delete `__pycache__` between runs. (3) A red run from an edit that fails to compile proves nothing; build first.
- 2026-09-05 · Tesseract

### `ids.Contains(s.TenantId.Value)` on a converted nullable `TenantId` throws only against Postgres
- **Symptom:** compiles, passes every fake-repository test, fails with «Expression of type TenantId cannot be used for parameter of type Nullable<TenantId>».
- **Cause / check:** only a `RequiresContainer` test translates the expression. Keep the DB filter to status/time/format and apply the tenant set after `ToListAsync`; add a real-database test for every new repository query.
- 2026-11-14 · Tesseract

### `''` collides in a unique index where `NULL` does not
- **Symptom:** an optional key relaxed from «must not be blank» to «may be empty» would put every row that omits it in one dedup slot (#4009, notifications; the reviewed comment claimed the tuple «works the same» for `""` and a real ref).
- **Cause / check:** Postgres treats two `NULL`s as distinct and two `''` as equal. Ask which one the optional key is stored as before relaxing a validation; a unique index over a nullable column needs `NULLS NOT DISTINCT` on purpose, not by accident.
- 2026-09-05 · Tesseract

### Before deleting something as «dead», grep `tests/` as well as `src/`
- **Symptom:** two CSS selectors with zero markup references were deleted; an architecture guard that reads `app.css` as text failed in CI (#4255).
- **Cause / check:** a test that reads a file by path depends on it with no `using`. Grep tests in the same sweep. A guard failing after a deletion needs a replacement guard where the live equivalent lives: the protection must move, not only the assertion.
- 2026-09-04 · Tesseract

### `dotnet ef migrations add` drops the SPDX line of the snapshot and puts a BOM in the file
- **Symptom:** `LicenseHeaderBoundaryGuardTests` (LIC-002) red on `main` after a PR that added a migration; `format` complains `CHARSET`.
- **Cause / check:** the regenerated `<Module>DbContextModelSnapshot.cs` has no SPDX identifier and a UTF-8 BOM; the new migration and its Designer need `// SPDX-License-Identifier: Apache-2.0` too (Designer: `// <auto-generated />` first, SPDX second). Run `pwsh ./scripts/tooling/license-headers.ps1` right after `migrations add`, then the Architecture project (also `WallClockReadGuardTests`). A migration for an xmin row version is emptied by hand (`AddColumn xmin` would fail).
- 2026-11-01 · Tesseract

### `tests/Architecture` can end `Test Run Aborted` with a PARTIAL count — only a full `Passed! … 1480` is a result
- **Symptom:** the strict Architecture run printed `Passed: 974` (earlier: 302) and `The active test run was aborted. Reason: Test host process crashed`; read as a pass, it would have been 506 tests unrun.
- **Cause / check:** the host process dies mid-run on this machine; the count is the tell. Re-run the project alone and read `Total:` against the known baseline (1480 on 2026-11-21); an aborted run is no measurement.
- 2026-11-21 · Tesseract (2nd occurrence: 11-20 · Tesseract)

