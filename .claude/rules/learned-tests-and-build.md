---
paths:
  - "tests/**"
  - "**/*.csproj"
  - "src/Modules/**/Migrations/**"
  - "dev.ps1"
---

# Learned gotchas — tests, build and CI

Trace ID: TRC-PROC-LEARNED-RULES-001

Scoped to tests, projects and migrations. Entry contract: `learned-gotchas.md`.

## Entries

### A `sed` that rewrites a clock read touches every line it matches, and TIME-004 reds CI when a file LOSES reads
- **Symptom:** `ci` red on `WallClockReadGuardTests.TheBaselineIsLoweredWhenAFileLosesReads` («EventDetail.razor: baseline 25, now 21») on a PR that only meant to add one key (#11593, 2026-11-27).
- **Cause / check:** to avoid a new `DateTimeOffset.UtcNow` I ran `sed 's/_model.StartUtc > DateTimeOffset.UtcNow;$/… CancelClockUtc;/'`; the `$`-anchored pattern also matched four older lines. Before committing a mechanical replace in a counted file, `git diff origin/main -- <file> | grep -E "^[-+].*(UtcNow|CancelClockUtc)"` must show only your own line; run `dotnet test tests/Architecture/FlowOS.Tests.Architecture --filter WallClockRead`.
- 2026-11-27 · Tesseract

### A new `OperatorAuditActions` constant or a new migration file reds CI on guards the build and the unit projects never run
- **Symptom:** #11531 (a `platform.subscriptions.grace_grant` action, a migration) was green locally and red on CI: `AuditLogPageTests.EveryActionAndSubjectKind_HasAPhrase_InBothLanguages` («no phrase for Audit.Action…»), and locally `LicenseHeaderBoundaryGuardTests` on the generated migration files; the PR was merged with the first still red and `main` went red.
- **Cause / check:** every action needs `Audit.Action.<key>` in `AdminResource.resx` AND `AdminResource.uk.resx` (Component project); `dotnet ef migrations add` writes no SPDX line (`pwsh ./scripts/tooling/license-headers.ps1`, Architecture project). After adding an action or a migration run the Component project's `AuditLogPageTests` and the whole Architecture project before pushing.
- 2026-11-26 · Brushka

### An in-memory database named inside the options lambda is a new, empty database for every scope
- **Symptom:** a user created through one `UserManager` scope was not found by the next (`FindByIdAsync` null, an NRE in the test helper), and before that 10 of 14 tests were green for the wrong reason (account counts of 0).
- **Cause / check:** `AddDbContext<…>(o => o.UseInMemoryDatabase("x-" + Guid.NewGuid()))` runs the lambda for every `DbContext`, so each scope gets its own store. Compute the name once outside it, and have one test create in one scope and read in another.
- 2026-11-25 · Tesseract

### Two tests on the shared `OutboxFixture` database collide on a slug; a new public read-model member needs two review lists
- **Symptom:** `PractitionerGalleryOrderPersistenceTests` red with `23505 ix_practitioner_profiles_slug` once a second test created `PractitionerProfile.Create(actorId, "Olena")`; a new member on `PublicPractitionerProfileDto` failed `AStudentFacingReadModel_HasExactlyTheMembersItWasReviewedWith` (Architecture) and `TheModel_HasNoMemberForAStudent` (Component) on a green build (#11406).
- **Check:** the slug comes from the display name (`$"Focus {Guid.NewGuid():N}"`); a new public-DTO member goes, with its reason, into `Allowed` of `StudentFacingReadModelsCarryNoOtherPersonGuardTests` and the member array of `SocialCardRendererTests`.
- 2026-11-25 · Brushka

### gitleaks' own `--baseline-path` cannot be committed to a public repository
- **Symptom / check:** a baseline with `Author`, `Email`, `Message`, `Date` blanked matched nothing: gitleaks 8.18.4 compares every field, so a usable one carries the author's e-mail. Keep fingerprints (`commit:file:rule:line`) and compare in `./dev.ps1 history-secrets`; dropping a line from `.gitleaks-history-baseline.txt` must make the stage name exactly that finding (#11157).
- 2026-11-23 · Brushka

### A new `public bool` transition in `Payment.cs` breaks `MembershipGrantCoversEverySettlementEvent` without touching an event
- **Symptom / check:** `EverySettlementEvent_HasARegisteredMembershipGrantHandler` lists `PaymentRefundOwed` after a method went `void` → `bool` (#11263): the guard splits `Payment.cs` on `\n    public void `, so a `public bool` body joins the previous settlement method. Keep a Payment transition `void`; run the WHOLE Architecture project after any edit of `Payment.cs`.
- 2026-11-23 · Tesseract

### A new release flag is four places, not one — `main` went red twice for it
- **Symptom:** after #11184 CI failed `ReleaseFlagOpsListTests.MirrorEqualsDeclaredFlagNames`, then flowos-ops CI `ReleaseFlagPassthroughGuardTests`; the table row and `appsettings.Staging.json` were done.
- **Cause / check:** the flag is also in `tests/Unit/FlowOS.Tests.Unit.BuildingBlocks.Application/ops-release-flags.txt`, flowos-ops `deploy/flowos/release-flags.txt`, and forwarded as `Release__<Area>__<Name>: ${…:-<default>}` in flowos-ops `deploy/flowos/{staging,prod,demo}/compose.yaml`. Run the `ReleaseFlag` tests of that unit project with the flowos-ops checkout beside it and open the ops PR in the same turn (`flowos pr open --pr-repo <flowos-ops> --branch <head> --issue N --relates`).
- 2026-11-22 · Tesseract

### A Component test: no started slot, no `Microsoft.Extensions.Time.Testing`, the EN copy
- **Symptom / check:** `ScheduleSlot.Create` throws `schedule.slot_start_in_past` for a «class that has started» test (it reads the REAL clock): build the slot in 2099 and move the `TimeProvider` of the code under test past its start. `CS0234` on `using Microsoft.Extensions.Time.Testing;` (`time-and-clocks.md` says to write it; wrong in `tests/Component` — declare a small clock class). `FlowOSTestContext` sets no culture, so `IStringLocalizer` uses the neutral `.resx`: assert the English value (16 of 30 new tests failed on «більше не продається» vs "This membership is no longer on sale.") and add the uk copy; for Ukrainian plural forms set `CurrentUICulture = new CultureInfo("uk")` in a try/finally (`StudioPlansSheetTests`).
- 2026-08-12 … 2026-11-20 · Brushka, Tesseract

### Local green is not CI's build — four gaps
- **Symptom:** CI red at **build** or **format** on a solution that built locally: `CA5394` / `RCS1075` after a plain build said `0 Warning(s)`; `xUnit2029` / `xUnit2012` (`Assert.Empty(x.Where(p))` → `Assert.DoesNotContain`); `CS4014`; `error WHITESPACE`; `WallClockReadGuardTests` TIME-004 after a test file lost its `UtcNow` reads.
- **Cause / check:** (1) an incremental strict build skips a project compiled without the flag: `dotnet build FlowOS.sln -c Debug --no-incremental -p:FlowOsStrictWarnings=true`; `dotnet test` has no `--no-incremental`: build, then `--no-build`. A NEW test file does recompile its project, so right after writing tests `dotnet build <test project> -c Debug -p:FlowOsStrictWarnings=true` shows the analyzer errors quickly (#11484, 2026-11-25). (2) the failing `error <ID>` is in `flowos pipeline status <run>`. (3) pre-commit runs `dotnet format whitespace` on staged files, CI `--verify-no-changes` with analyzers: one property per line. (4) the clock baseline only shrinks: `FLOWOS_UPDATE_CLOCK_BASELINE=1 dotnet test tests/Architecture/FlowOS.Tests.Architecture --filter WallClockRead`, commit the changed line.
- 2026-08-13 … 2026-11-25 · Tesseract, Brushka

### A change breaks test code the Web build never compiles — grep `tests/` for the OLD thing
- **Symptom:** Web and Architecture green, CI red — a test builds a changed record/DTO positionally; a hand-built `ServiceCollection` fails «Unable to resolve service …» after a handler gained a dependency (#7450); a new exception subclass or default interface method (#10505); a guard reading a stylesheet as TEXT (a rule moved to `@container`, #11304; a second `@media` of the same query placed first, #11498); a `config/**` JSON copied by `<Content Include>` (#2743); a new repository-interface member (the TestKit fake and every NSubstitute setup, #11381).
- **Cause / check:** the host does not compile `tests/**`; a hand-built DI names dependencies the compiler cannot see; a test reading a file by path has no `using` edge. Before the push grep ALL test projects for the old query, selector, key, `new TypeName`, `AddScoped<TheHandler>`, `Throws.*<BaseType>` (strict wants the three standard exception constructors, RCS1194) and `--include=*.csproj` for a copied file; a stylesheet edit runs the Component project; the strict SOLUTION build is CI's.
- 2026-07-08 … 2026-11-25 · Tesseract, Brushka

### A test run's COUNT is the tell — stale assembly, stale compile list, aborted host
- **Symptom:** `CS0117` for a member that just compiled; «21/21 passed» with new tests not counted; a strict Architecture run printed `Passed: 974` (earlier 302) after `Test Run Aborted`.
- **Cause / check:** the test project can hold an older Web assembly (compare DLL mtimes, `dotnet clean`); MSBuild lists Compile items when the project starts, so a file saved later is missing; the host can die mid-run. Read `Total:` against the last run's and re-run alone; no `Passed!` / `Failed!` line is no measurement; an edit after the last green run, or a branch switch under a background build, voids that result. A step's `$GITHUB_STEP_SUMMARY` («0 files scanned», #11311) is on the run page, not in `gh run view --log`.
- 2026-08-13 … 2026-11-25 · Tesseract, Brushka

### A mutation control can lie five ways
- **Symptom:** four of five mutation-proven guards had measured nothing; a mutation that did not compile read as a pass; an uncommitted fix vanished (twice); an absence check could not fail (#11479).
- **Check:** (1) `git checkout -- <file>` wipes an UNCOMMITTED fix: restore from a copy; the unmutated control failing at the end is the tell. (2) A same-second, same-size restore leaves `__pycache__` valid: delete it between runs. (3) A mutation that does not compile proves nothing either way — the old binary runs, red or green (a removed argument: CS9113 «parameter is unread», 26.11): build first, read `Build succeeded`; under the strict build mutate with `if (false && …)`, not by deleting code. (4) No `Passed!` / `Failed!` line is no measurement: read a log file, not a pipe. (5) An ABSENCE assertion read right after an async continuation passes before it ran: `await cut.InvokeAsync(() => { })` queues behind it; remove the guard once, see it red. (6) A TIE-BREAK test passes unmutated when the rows were inserted in the order the tie-break returns (a heap keeps insertion order) and «red» when its fixture throws (a lead with a mail address as contact, 26.11): seed against the direction of the tie-break, and read the failure text of the red run.
- 2026-09-05 … 2026-11-26 · Tesseract

### `ids.Contains(s.TenantId.Value)` on a converted nullable `TenantId` throws only against Postgres
- **Symptom / check:** compiles, passes every fake-repository test, fails with «Expression of type TenantId cannot be used for parameter of type Nullable<TenantId>» — only a `RequiresContainer` test translates it. Filter in the DB, apply the tenant set after `ToListAsync`, and add a real-database test for every new repository query (a list query also loads no page `Blocks` unless it `Include`s them: `ContentPageBlocksIncludeTests`).
- 2026-11-14 · Tesseract, Brushka

### `dotnet ef migrations add` drops the SPDX line of the snapshot and puts a BOM in the file
- **Symptom / check:** `LicenseHeaderBoundaryGuardTests` (LIC-002) red on `main` after a migration, `format` says `CHARSET`: the regenerated `<Module>DbContextModelSnapshot.cs` has no SPDX line and a UTF-8 BOM (the migration and its Designer need it too; Designer: `// <auto-generated />` first). Run `pwsh ./scripts/tooling/license-headers.ps1` right after `migrations add`, then the Architecture project. **Also:** a column with `HasDefaultValueSql("now()")` is generated as `AddColumn(..., defaultValueSql)`, which stamps EVERY existing row with the migration's own time; to keep old rows NULL add the column without a default and `ALTER COLUMN … SET DEFAULT now()` in a `Sql(...)` after it, then prove it on a real PostgreSQL (`AddUserCreatedAtTests`, mutation: drop the default and the stamp test goes red).
- 2026-11-01, 2026-11-26 · Tesseract, Brushka

### NSubstitute throws `AmbiguousArgumentsException` when a matcher and a raw value share a type
- **Symptom / check:** `x.Find(Arg.Any<PlatformActorId>(), Student, …)` → «more than one argument of type PlatformActorId»: use `Arg.Any<T>()` for every argument of that type, read the real one with `call.ArgAt<T>(i)` in `Returns`.
- 2026-11-25 · Tesseract
