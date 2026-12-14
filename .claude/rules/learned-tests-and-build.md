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

### A scripted block replacement that ends at «the first `    }`» ends inside a deeper `        }`, and a filtered run does not show it
- **Symptom:** #12797 merged with one stray `}` in `EventOwnerView.razor`: a cancelled class with no studio drew its roster, two Component tests failed on `main` (the PR's CI had been cancelled).
- **Cause / check:** `s.index("    }\n", start)` matches the tail of `        }\n`, so the cut stopped a level early. After a scripted edit of a block read `git diff` around both ends, then run the WHOLE Component project, not the three classes touched, before the push.
- 2026-12-13 · Tesseract

### `build | grep … && dotnet test --no-build` tests the OLD binary when the build fails
- **Symptom:** a changed interface left a fake in another test file unimplemented (CS0535), yet the same command printed «Passed! 318» (#7558 layer 4).
- **Cause / check:** a pipeline's exit status is its LAST command's, so `&&` after `… | grep | sort | head` runs on a failed build. Read `Build succeeded` before the count, or `set -o pipefail`; after changing an interface, `git grep -nE "[:,.] *IThatInterface\b" -- tests` for every fake — a fake may name it fully qualified (`: FlowOS.Web.Attendance.IWalkInPaymentClient`, missed by `": I…"` on 12-03, #12056).
- 2026-12-02 · Tesseract

### The first caller of a handler reds `main` on a guard, and four small things only the whole Architecture project shows
- **Symptom:** #11894 turned `main` red: `OrphanedHandlerGuardTests` «now HAVE callers — remove from KnownOrphans»; also `ORDER-001` (`ToListAsync` with no `OrderBy`), TIME-003 (`UtcNow` in a test), xUnit1031 (`.Result`).
- **Check:** the PR that adds the first caller removes the handler's `KnownOrphans` row (and the comment above it); run the WHOLE Architecture project before the first push, not after the merge. A side-fix branch named `…-<issue>` closes that issue on merge.
- 2026-12-01 · Tesseract

### A `sed` that rewrites a clock read touches every line it matches, and TIME-004 reds CI when a file LOSES reads
- **Cause / check:** an anchored pattern meant for one line matched four older ones; a scripted replace of a shared constructor tail (`…, _plan, TimeProvider.System)`) also edited the sibling `ConfirmHallRentalHandler` call (CS1729, 12-14). After a mechanical replace in a counted file, `git diff origin/main -- <file>` must show only your own lines; run the Architecture filter `WallClockRead`.
- 2026-11-27 · Tesseract

### A new `OperatorAuditActions` constant or a new migration file reds CI on guards the build and the unit projects never run
- **Cause / check:** every action needs `Audit.Action.<key>` in `AdminResource.resx` AND `AdminResource.uk.resx` (Component project); `dotnet ef migrations add` writes no SPDX line (`pwsh ./scripts/tooling/license-headers.ps1`, Architecture project). After adding an action or a migration run the Component project's `AuditLogPageTests` and the whole Architecture project before pushing.
- 2026-11-26 · Brushka

### An in-memory database named inside the options lambda is a new, empty database for every scope
- **Cause / check:** `AddDbContext<…>(o => o.UseInMemoryDatabase("x-" + Guid.NewGuid()))` runs the lambda for every `DbContext`, so each scope gets its own store. Compute the name once outside it, and have one test create in one scope and read in another.
- 2026-11-25 · Tesseract

### Two tests on the shared `OutboxFixture` database collide on a slug; a new public read-model member needs two review lists
- **Symptom:** `PractitionerGalleryOrderPersistenceTests` red with `23505 ix_practitioner_profiles_slug` once a second test created `PractitionerProfile.Create(actorId, "Olena")`; a new member on `PublicPractitionerProfileDto` failed `AStudentFacingReadModel_HasExactlyTheMembersItWasReviewedWith` (Architecture) and `TheModel_HasNoMemberForAStudent` (Component) on a green build (#11406).
- **Check:** the slug comes from the display name (`$"Focus {Guid.NewGuid():N}"`); a new public-DTO member goes, with its reason, into `Allowed` of `StudentFacingReadModelsCarryNoOtherPersonGuardTests` and the member array of `SocialCardRendererTests`.
- 2026-11-25 · Brushka

### A new release flag is four places, not one — `main` went red twice for it
- **Cause / check:** the flag is also in `tests/Unit/FlowOS.Tests.Unit.BuildingBlocks.Application/ops-release-flags.txt`, flowos-ops `deploy/flowos/release-flags.txt`, and forwarded as `Release__<Area>__<Name>: ${…:-<default>}` in flowos-ops `deploy/flowos/{staging,prod,demo}/compose.yaml`. Run the `ReleaseFlag` tests of that unit project with the flowos-ops checkout beside it and open the ops PR in the same turn (`flowos pr open --pr-repo <flowos-ops> --branch <head> --issue N --relates`).
- 2026-11-22 · Tesseract

### A Component test: no started slot, no `Microsoft.Extensions.Time.Testing`, the EN copy
- **Symptom / check:** `ScheduleSlot.Create` throws `schedule.slot_start_in_past` for a «class that has started» test (it reads the REAL clock): build the slot in 2099 and move the `TimeProvider` of the code under test past its start. `CS0234` on `using Microsoft.Extensions.Time.Testing;` (`time-and-clocks.md` says to write it; wrong in `tests/Component` — declare a small clock class). `FlowOSTestContext` sets no culture, so `IStringLocalizer` uses the neutral `.resx`: assert the English value (16 of 30 new tests failed on «більше не продається» vs "This membership is no longer on sale.") and add the uk copy; for Ukrainian plural forms set `CurrentUICulture = new CultureInfo("uk")` in a try/finally (`StudioPlansSheetTests`).
- 2026-08-12 … 2026-11-20 · Brushka, Tesseract

### Local green is not CI's build — four gaps
- **Cause / check:** (1) an incremental strict build skips a project compiled without the flag: `dotnet build FlowOS.sln -c Debug --no-incremental -p:FlowOsStrictWarnings=true`; `dotnet test` has no `--no-incremental`: build, then `--no-build`. A new test file recompiles its project: `dotnet build <test project> -p:FlowOsStrictWarnings=true` shows analyzer errors quickly. (2) the failing `error <ID>` is in `flowos pipeline status <run>`. (3) pre-commit runs `dotnet format whitespace` on staged files, CI `--verify-no-changes` with analyzers: one property per line. (4) the clock baseline only shrinks: `FLOWOS_UPDATE_CLOCK_BASELINE=1 dotnet test tests/Architecture/FlowOS.Tests.Architecture --filter WallClockRead`, commit the changed line.
- A plain build hid three `CS8604` (#11890): a nullable module in `await using (module.ConfigureAwait(false))` fails only with `-p:FlowOsStrictWarnings=true`; build `tests/Component` strict BEFORE the first push.
- 2026-08-13 … 2026-11-25 · Tesseract, Brushka

### A change breaks test code the Web build never compiles — grep `tests/` for the OLD thing
- **Cause / check:** the host does not compile `tests/**`; a hand-built DI names dependencies the compiler cannot see; a test reading a file by path has no `using` edge. Before the push grep ALL test projects for the old query, selector, key, `new TypeName`, `AddScoped<TheHandler>`, `Throws.*<BaseType>` (strict wants the three standard exception constructors, RCS1194) and `--include=*.csproj` for a copied file; a stylesheet edit runs the Component project; the strict SOLUTION build is CI's.
- **Again 2026-12-01 (#11918 reddened `main`):** removing `?phone=` from a redirect, I grepped `tests/` for `phase=code` and ran the classes whose names I knew; two Integration.Web tests that asserted `phone=` in the Location (`RegisterDefaultFacet…`, `RegistrationProvesThePhone…`) were in neither. Grep the OLD fragment itself (`phone=`) over `tests/Integration` AND `tests/Component`, read each hit, and run the whole project (`DOCKER_HOST=unix:///run/user/$(id -u)/podman/podman.sock TESTCONTAINERS_RYUK_DISABLED=true`) before the first push.
- 2026-07-08 … 2026-12-01 · Tesseract, Brushka

### A test run's COUNT is the tell — stale assembly, stale compile list, aborted host
- **Cause / check:** the test project can hold an older Web assembly (compare DLL mtimes, `dotnet clean`); MSBuild lists Compile items when the project starts, so a file saved later is missing; the host can die mid-run. Read `Total:` against the last run's and re-run alone; no `Passed!` / `Failed!` line is no measurement; an edit after the last green run, or a branch switch under a background build, voids that result. A step's `$GITHUB_STEP_SUMMARY` is on the run page, not in `gh run view --log`.
- 2026-08-13 … 2026-11-25 · Tesseract, Brushka

### A mutation control can lie, and harm
- **Symptom:** four of five mutation-proven guards had measured nothing; a mutation that did not compile read as a pass; a fix vanished (twice); an absence check could not fail (#11479); `--no-build` after mutations deleted local rows (#11704).
- **Check:** (1) `git checkout -- <file>` wipes an UNCOMMITTED fix: restore from a copy. (2) A same-second, same-size restore leaves `__pycache__` valid: delete it. (3) A mutation that does not compile proves nothing either way — the old binary runs, red or green (a removed argument: CS9113): build first, read `Build succeeded`; under the strict build mutate with `if (false && (…))` around the WHOLE condition (`false && A || B` still runs B; a bare `if (false) stmt;` is CS0162 and never compiles), or empty an argument (`list.Take(0).ToList()`), not by deleting code. (4) An ABSENCE assertion read right after an async continuation passes before it ran: `await cut.InvokeAsync(() => { })` queues behind it; remove the guard once, see it red. (5) A TIE-BREAK test passes unmutated when rows were inserted in the order the tie-break returns, and «red» when its fixture throws: seed against the tie-break and read the failure text. (6) Restoring the source leaves the LAST mutant's binary: end the script with a rebuild. (7) A background `--no-build` suite still running while you mutate in the foreground tests the MUTANT: two «failures» of #11995's new tests were that, not the fix (12-02) — mutate only after the background run reports, or give it its own build.
- 2026-09-05 … 2026-12-02 · Tesseract, Brushka

### `ids.Contains(s.TenantId.Value)` on a converted nullable `TenantId` throws only against Postgres
- **Symptom / check:** compiles, passes every fake-repository test, fails with «Expression of type TenantId cannot be used for parameter of type Nullable<TenantId>» — only a `RequiresContainer` test translates it. Filter in the DB, apply the tenant set after `ToListAsync`, and add a real-database test for every new repository query (a list query also loads no page `Blocks` unless it `Include`s them: `ContentPageBlocksIncludeTests`).
- 2026-11-14 · Tesseract, Brushka

### `dotnet ef migrations add` drops the SPDX line of the snapshot and puts a BOM in the file
- **Symptom / check:** `LicenseHeaderBoundaryGuardTests` (LIC-002) red on `main` after a migration, `format` says `CHARSET`: the regenerated `<Module>DbContextModelSnapshot.cs` has no SPDX line and a UTF-8 BOM (the migration and its Designer need it too; Designer: `// <auto-generated />` first). Run `pwsh ./scripts/tooling/license-headers.ps1` right after `migrations add`, then the Architecture project. A migration that changes ROWS by SQL raises no domain event, so event-made rows (an action item) stay: say so in the PR; test it on a real PostgreSQL with `IMigrator.MigrateAsync(<previous>)`, insert, `MigrateAsync(<this>)` (`HallRentalLiveWindowIndexTests`, #8013). **Also:** a column with `HasDefaultValueSql("now()")` is generated as `AddColumn(..., defaultValueSql)`, which stamps EVERY existing row with the migration's own time; to keep old rows NULL add the column without a default and `ALTER COLUMN … SET DEFAULT now()` in a `Sql(...)` after it, then prove it on a real PostgreSQL (`AddUserCreatedAtTests`, mutation: drop the default and the stamp test goes red).
- 2026-11-01, 2026-11-26 · Tesseract, Brushka

### A fake registered before `UseClient` in `EventDetailPageTests` is silently replaced
- **Symptom / check:** three tests failed on an empty step (#11698): the helper `UseClient` registers `NullWalkInPaymentClient`. Register your fake AFTER it.
- 2026-11-28 · Brushka

### NSubstitute throws `AmbiguousArgumentsException` when a matcher and a raw value share a type
- **Symptom / check:** `x.Find(Arg.Any<PlatformActorId>(), Student, …)` → «more than one argument of type PlatformActorId»: use `Arg.Any<T>()` for every argument of that type, read the real one with `call.ArgAt<T>(i)` in `Returns`.
- 2026-11-25 · Tesseract
