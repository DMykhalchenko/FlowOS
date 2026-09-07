# Build / Lint Warning Audit (#2386, fixes #2393)

Trace ID: TRC-PROC-QUALITY-001

A full-solution warning audit and triage. Baseline captured 2026-07-11; the tree is warning-free after
the fixes below. The standing guard that keeps it that way is #2394.

## Inventory (baseline, before fixes)

Captured from `dotnet restore FlowOS.sln --force` and `dotnet build FlowOS.sln -c Debug --no-incremental`
(and a `-c Release` pass — the config the Containerfile publishes), grouped by **code**, not occurrence.

| Code | Count | Where | Meaning | Triage |
|---|---|---|---|---|
| CS8604 | 5 | `CreateMembershipPage.razor`, `CreateProductPage.razor`, `CreateSlotPage.razor` | Possible null ref argument — `IsEdit ? Localizer["k"] : null` passes a nullable `LocalizedString` through the implicit `→ string?` operator | **Fixed** — use `.Value` so the ternary is `string?` and skips the operator |
| NU1608 | 2 | `FlowOS.Tests.Component` (restore) | HtmlSanitizer exact-pins AngleSharp 0.17.1; bUnit pulls 1.4.0 into the test project | **Suppressed, scoped + documented** (below) |
| RCS1155 | 1 | `SeedImages.cs` | Use `StringComparison` when comparing strings | **Fixed** — `.Equals(".png", StringComparison.OrdinalIgnoreCase)` |
| CS0105 | 1 | `PractitionerContentHubPageTests.cs` | Duplicate `using` directive | **Fixed** — removed the duplicate |

## NU1507 — reproduced on a build node, and the shield was not where it was thought to be

#2386 flagged NU1507 ("2 package sources defined, map with package source mapping") as the
highest-volume warning. This section used to conclude that it **does not occur in the committed
configuration** — a single source (`<clear/>` + nuget.org) means NU1507 cannot fire, and a second feed
appears only on a machine that added one, e.g. to install the `flowos` global tool. Every sentence of
that was true, and the conclusion drawn from it was wrong in two ways (flowos-ops#1554).

**First, "only on a dev machine" is where the fleet lives.** A Windows build node must register the
GitHub Packages feed to install the CLI, because credentials can only be stored on a registered
source. On DESKTOP-1B0B89L, 2026-09-01, that produced NU1507 as an **error** on every csproj — the CI
restore step runs with `TreatWarningsAsErrors=true` — and four consecutive runs died at `restore`,
taking FlowOS#4850 and FlowOS#4852 down with them. The node registered, heartbeated and reported the
correct CLI build throughout, so nothing short of running a job could see it.

**Second, the committed configuration was not being read.** The file was at `.nuget/NuGet.Config`, and
NuGet's config walk visits each *directory* from the project upward — a `.nuget` subfolder is not on
that path. Measured with an isolated HOME carrying a two-source user config: with the shield under
`.nuget/`, both sources stayed visible; with it at the repository root, one did. `dev.ps1` named the
file explicitly on the command line, which is why local builds behaved as documented; CI runs a bare
`dotnet restore` and never saw it.

The file now sits at the repository root, where the walk finds it, and `NuGetSourceShieldTests`
asserts both the location and that a second source cannot be added without a `packageSourceMapping`.
The original decision not to add a blanket `* → nuget.org` mapping stands and is unchanged: it would
be inert for a single source, and `<clear/>` already answers the question NU1507 asks.

## NU1608 — suppressed with reason (test-only)

The AngleSharp version conflict is **test-only**. `HtmlSanitizer` (a `FlowOS.Web` production dependency)
exact-pins `AngleSharp = 0.17.1`; bUnit (a Component-test dependency) pulls `AngleSharp 1.4.0`, and NuGet
resolves the higher version. Production is unaffected — `FlowOS.Web` has no bUnit, so HtmlSanitizer binds
its own 0.17.1 there. The two exact pins cannot be reconciled without downgrading bUnit. Suppressed via
`<NoWarn>NU1608</NoWarn>` scoped to `FlowOS.Tests.Component.csproj` (not globally), with an in-file comment.

## Other tooling — verified not wired (no warnings to audit)

Per the DoD's "verify before assuming they run": there is **no** shellcheck, markdownlint/`mdl`, or
PowerShell `PSScriptAnalyzer` step in `.githooks/`, `.claude/hooks/`, `dev.ps1`, `scripts/`, or the daemon
pipeline. These tools emit no warnings because they are not part of any gate. Adopting one would be a
separate proposal, not a warning to triage here.

## Container build

`Containerfile` is clean under a linter's eye: base images are tag-pinned (`sdk:10.0`, `aspnet:10.0`),
stage aliases use uppercase `AS`, and there are no deprecated instructions. The only compile warnings a
`podman build` surfaces come from the `dotnet publish -c Release` step — now zero (verified directly).
Remaining container-build output is apt/debconf informational noise, not actionable warnings.

## Result

`dotnet restore` and `dotnet build` (Debug and Release) are both **warning-free** after these fixes, with
no net-new warnings introduced.

## Second baseline — the analyzer surface widened (#4207, 2026-08-19)

The audit above was taken against the analyzer set that was actually enabled, which was **narrower than
the configuration read**: `AnalysisLevel=latest` picks the rule version, `AnalysisMode` was unset, and a
`category-Security.severity = warning` line in `.editorconfig` cannot switch on a rule the mode leaves
off. #4207 sets `AnalysisModeSecurity=All`; this is the same shape of inventory for what that surfaced.

| Code | Count | Where | Meaning | Triage |
|---|---|---|---|---|
| CA2100 | 24 | `MigrationHistoryBackfill.cs`, `ProCutoverGrandfatherBackfill.cs`, 5 test-infrastructure files | Review SQL queries for security vulnerabilities | **Scoped exception, documented** — every site interpolates a compile-time literal schema/table name; an identifier cannot be parameterised, so there is no fix, only a narrower scope. Rule stays `warning` elsewhere. |
| CA5394 | 20 | `FlowAvatar.razor` | `Random` is an insecure RNG | **Scoped exception, documented** — `new Random(StableHash(…))` is deliberately reproducible so a person's avatar renders identically every time; a CSPRNG would break the feature, not secure it. |

Net: **44 diagnostics, 0 defects**, and the tree stays warning-free in Release, so #2394 keeps its
meaning.

**Measured and rejected in the same pass:** `AnalysisMode=Recommended` → **10,442 warnings, 24 codes**,
of which **9,346 are CA1707** (underscores in identifiers) against the `Method_Scenario` test naming
`AGENTS.md` requires. The remaining ~1,096 are a separate triage; do not adopt the broader mode without
disabling CA1707 first, or the gate will contradict the repo's own convention.

## Regression guard (#2394)

The count is held at zero by a config-level gate in `Directory.Build.props`: `TreatWarningsAsErrors` is
**off in local Debug** (warnings stay advisory, iteration isn't blocked) and **on in Release** — the
configuration both the daemon CI (`dotnet build -c Release`, flowos-ops `CiCommand`) and the Containerfile
publish use. A warning regression therefore turns `flowos/ci` red and cannot be merged, while local Debug
builds keep surfacing warnings without failing. Only genuine warning-severity diagnostics are promoted;
Roslynator/IDE suggestion-severity hints are unaffected. Override with `-p:FlowOsStrictWarnings=true|false`.
Verified: an injected `#warning` fails the Release build (`error CS1030`) but not the Debug build.

---

# Second pass — baseline 2026-08-19 (#4190)

The 2026-07-11 pass above stays as history. This pass re-ran the same inventory 39 days and ~1 700
commits later, and — per the task's own framing — did **not** stop at the warning count: it re-verified
that every existing suppression still suppresses something real, by removing it and measuring.

## Live warnings

| Code | Count | Where | Meaning | Triage |
|---|---|---|---|---|
| NU1903 | 15 (8 projects) | every test project transitively referencing `Testcontainers.PostgreSql` | `SSH.NET` 2023.0.0 has a known **high severity** vulnerability ([GHSA-q939-rpr3-3284](https://github.com/advisories/GHSA-q939-rpr3-3284)) | **Fixed** — `Testcontainers.PostgreSql` 3.10.0 → 4.14.0, which no longer drags the vulnerable pin |

Everything else is zero: `dotnet build FlowOS.sln -c Debug --no-incremental` and the `-c Release`
equivalent each reported **15 Warning(s), 0 Error(s)** before the fix — all fifteen NU1903 — and
**0 Warning(s), 0 Error(s)** after. No CS/CA/RCS/IDE diagnostic occurs anywhere in the solution.

`SSH.NET` is transitive through Testcontainers, never referenced directly. The 4.x bump obsoletes the
parameterless `PostgreSqlBuilder()` constructor (`CS0618`), so the nine call sites now pass the image to
the constructor — `new PostgreSqlBuilder("postgres:16-alpine")` — instead of chaining `.WithImage(…)`.
The alternative considered and rejected was pinning `SSH.NET` directly: central transitive pinning is on
(`CentralPackageTransitivePinningEnabled`), so a one-line `<PackageVersion>` would have silenced the
audit — while leaving Testcontainers 3.10 binding against an SSH.NET major it was never built for, in a
code path (SSH-over-Docker) we do not exercise. That fails quietly, in tests, on some future host.

## The regression guard did not hold — and the count is why nobody noticed (#2394 re-verified)

**This is the finding of the pass.** A high-severity advisory sat on `main` behind a green `flowos/ci`.

Measured, same command (`dotnet build FlowOS.sln -c Release --no-restore`, exactly what the daemon's
`CiCommand` runs), same tree:

- **cold build** (`--no-incremental`, or a project whose outputs are stale) → `error NU1903: Warning As
  Error`, **exit 1**.
- **warm build** (every project up to date) → the same NU1903 lines print as plain `warning`, **exit 0**.
- **CI node `flowos-dev-host`**, run `10c7a6ea`, build step: `8 Warning(s) / 0 Error(s)`, exit 0 — the
  warm shape. The node reuses its worktree (`~/.flowos/ci/FlowOS/.flowos-worktrees/<hash>`) across runs.

So `TreatWarningsAsErrors` promotes a **restore-origin** warning only when the project is actually
rebuilt; when it is replayed from the assets file for an up-to-date project it stays a warning. The
guard is real for compiler and analyzer diagnostics — an injected `#warning` still fails Release, as the
2026-07-11 pass verified — but for `NU*` codes it holds only on a cold build, which CI is not.

Two consequences worth stating plainly:

1. Any NuGet audit or restore warning (`NU1608`, `NU1903`, …) introduced from now on will pass CI green.
2. The CI `restore` step compounds it: `dotnet restore` runs with no `-c Release`, so `Configuration`
   defaults to Debug and `TreatWarningsAsErrors` is `false` there by design — the one step that *does*
   evaluate the audit cannot fail on it.

Filed as flowos-ops#1274 (the fix is in `CiCommand`, not in this repo). Not worked around here: a local
`<WarningsAsErrors>NU1903</WarningsAsErrors>` would inherit the same warm-cache replay and produce a
guard that *looks* fixed.

## Suppressions — each removed, rebuilt, and measured

Removing a suppression and finding the diagnostic reappear is the only thing that distinguishes a
justified suppression from one whose reason expired. All of them were neutralised at once
(`.editorconfig` severities raised to `warning`, `#pragma`s commented, `[SuppressMessage]` attributes
deleted, `<NoWarn>` emptied) and the solution rebuilt.

| Suppression | Diagnostics it hides today | Verdict |
|---|---|---|
| `#pragma warning disable CA5350` ×4 — `LiqPaySignatureService`, `LiqPayBillingSignature`, and the two payment integration tests that sign fixtures | 8 × CA5350 (weak algorithm SHA1) | **Kept.** LiqPay v3 mandates `base64(SHA1(key+data+key))`; the algorithm is the provider's, not a choice of ours, and the two test sites must compute the same signature the provider would. |
| `[SuppressMessage("Reliability", "CA1001")]` on `PaymentWebhookEndpointTests`, `PublicSurfaceExistenceMiddlewareTests`, `ScheduleCreateEndpointTests` | 3 × CA1001 (owns disposable `_factory`, not `IDisposable`) | **Kept.** Each really does own a disposable `WebApplicationFactory` released in `IAsyncLifetime.DisposeAsync`, which CA1001 cannot see. |
| the same attribute on `SitemapEndpointTests` | **none** | **Removed.** The type owns no disposable field at all — it takes a `ScenarioWorld` class fixture. The suppression outlived the field it was written for, and the count-based guard cannot see a suppression that suppresses nothing. |
| `<NoWarn>NU1608</NoWarn>` in `FlowOS.Tests.Component.csproj` | 2 × NU1608 at restore, 8 at build | **Kept.** Unchanged since the first pass: `HtmlSanitizer` 9.0.892 still exact-pins `AngleSharp 0.17.1`, bUnit 2.7.2 still pulls a higher one, and only this project sees both. |
| `dotnet_diagnostic.CA1000.severity = none` | 4 × CA1000 — `PagedResult<T>.From`, and `NotificationsAdminResult<T>.Success/ValidationError/Failure` | **Kept**, comment widened. The `.editorconfig` note named only `PagedResult<T>`; three more sites of the *same* deliberate pattern (static factories on a generic result record) have appeared since, which is exactly the case a blanket severity override hides — so the note now describes the pattern rather than one example. |
| `dotnet_diagnostic.RCS1139.severity = none` | **88 violations across 55 files** under `dotnet format analyzers --verify-no-changes` (exit 2) | **Kept.** The reason recorded in flowos-ops#797/#803 still holds. It produces **nothing** at build time — it is a format-gate rule only, so a build-only probe would have wrongly called it inert. **Since FlowOS#5256 that cuts the other way:** `ci` no longer runs the `analyzers` pass (the step is `dotnet format whitespace` and the gate is the strict build), so raising this to `warning` would no longer break CI on 55 files — it would be silently INERT there. This is the one row in this table where "raise the severity" stopped being a gating change. |
| `dotnet_diagnostic.CS1591.severity = none` | 0 at build; **346 in a single project** with `-p:GenerateDocumentationFile=true` | **Kept, and documented as currently unreachable.** No project in the solution sets `GenerateDocumentationFile`, so CS1591 cannot fire at all today. It is a precondition guard, not dead config: enabling XML docs anywhere turns Release red immediately without it. Recorded here so the next pass does not re-derive it. |
| `<NuGetAuditSuppress>` for the AngleSharp advisory (`Directory.Build.props`) | the GHSA-pgww-w46g-26qg audit warning | **Kept.** Same pin, same reasoning; `AngleSharpAdvisorySuppressionTests` already fails the day HtmlSanitizer ships AngleSharp ≥ 1.5.0, so it cannot outlive its reason silently. |
| `#pragma warning disable 612, 618` ×182 | obsolete-API use inside EF Core migrations | **Out of scope, by construction.** Every one is in a `Migrations/*.Designer.cs` or `*ModelSnapshot.cs` emitted by `dotnet ef`; they are regenerated, not authored, and editing them is meaningless. Counted here so a future pass does not mistake them for hand-written suppressions. |

No other suppression mechanism exists in the tree: no `-warnaserror` or `FlowOsStrictWarnings` exclusion
in `dev.ps1`, `Containerfile`, `scripts/`, or `.githooks/`, and no `<NoWarn>` outside the one above.

## Result

`dotnet restore`, `dotnet build -c Debug` and `dotnet build -c Release` (strict, `--no-incremental`) are
all **0 Warning(s), 0 Error(s)** after this pass, and one suppression fewer than before it.
