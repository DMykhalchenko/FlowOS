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

## NU1507 — does not reproduce

#2386 flagged NU1507 ("2 package sources defined, map with package source mapping") as the highest-volume
warning. **It does not occur in the committed configuration.** `.nuget/NuGet.Config` declares a single
source (`<clear/>` + nuget.org), and NU1507 only fires with **two or more** unmapped sources. It appears
only on a dev machine that has added a second feed — e.g. the `FLOWOS_CLI_SOURCE` pre-release feed used to
install the `flowos` global tool. A blanket `packageSourceMapping` (`* → nuget.org`) was deliberately
**not** added: it would be inert for the single committed source and risks steering solution restore away
from a legitimately-added private feed. If a second solution-restore source is ever committed, add its
mapping alongside then.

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

## Regression guard (#2394)

The count is held at zero by a config-level gate in `Directory.Build.props`: `TreatWarningsAsErrors` is
**off in local Debug** (warnings stay advisory, iteration isn't blocked) and **on in Release** — the
configuration both the daemon CI (`dotnet build -c Release`, flowos-ops `CiCommand`) and the Containerfile
publish use. A warning regression therefore turns `flowos/ci` red and cannot be merged, while local Debug
builds keep surfacing warnings without failing. Only genuine warning-severity diagnostics are promoted;
Roslynator/IDE suggestion-severity hints are unaffected. Override with `-p:FlowOsStrictWarnings=true|false`.
Verified: an injected `#warning` fails the Release build (`error CS1030`) but not the Debug build.
