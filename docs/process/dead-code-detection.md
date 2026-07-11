# Dead-Code Detection — Evaluation & Adopted Approach (#2385, #2391, #2392)

Trace ID: TRC-PROC-QUALITY-001

Research into free/OSS dead-code detection, the tooling adopted, and the one real cleanup it surfaced.
Baseline: 2026-07-11.

## Tools evaluated

| Tool | License | Verdict |
|---|---|---|
| **Roslynator CLI** (`roslynator analyze`) | MIT | **Rejected as a dead-code gate.** Solution mode is broken on the .NET 10 host (`Microsoft.Build.Framework 15.1.0.0` incompatibility in the new `.sln` parser). Per-project mode works but has **no cross-project public-symbol reachability** — it found **0** true dead code across 53 projects at a ~90%+ false-positive rate (its "unused" hits are minimal-API/Blazor framework-bound params). It stays as a *build analyzer* for style/perf; it adds nothing for dead code. |
| **Build-native analyzer rules** (CA1823, RCS1213) | already referenced | **Adopted** (below). Run at build time with the analyzers already in the tree — no extra config — and caught real unused fields/members. |
| **IDE00xx** (IDE0051/IDE0052) | built-in | Not used: they need `EnforceCodeStyleInBuild=true` and otherwise run **in-IDE only**, so they can't gate CI. CA1823/RCS1213 cover the same ground at build time. |
| **JetBrains ReSharper CLI (InspectCode)** | free CLI | The *only* free tool that does true solution-wide public-dead-code reachability — but a ~200MB+ download and a heavyweight solution load. Recommended as an **occasional manual audit**, not a standing gate. |
| **Razor-component / dead-CSS-class detection** | — | **No free turnkey tool exists** (C# analyzers don't parse `.razor` cross-references or `.razor.css` usage). See the gap section. |

## Adopted: promote CA1823 + RCS1213 to `warning` (the standing local-dead-code gate, #2392)

`.editorconfig` now sets `dotnet_diagnostic.CA1823.severity = warning` (unused field) and
`dotnet_diagnostic.RCS1213.severity = warning` (unused member). Both run at **build** time. Combined with
the #2394 Release warnings-as-errors gate, a newly-introduced unused private field or member **fails
`flowos/ci`** — a real regression gate at zero extra tooling cost. These are **private-scope** rules: they
do not flag whole unreferenced public components (see the canon caveat below). Unused-*parameter* rules
(IDE0060/CA1801/RCS1163) are deliberately left at suggestion — they false-positive on framework-bound
handler signatures (minimal-API / Blazor lifecycle parameters).

## Findings report (the real run) & cleanup (#2391)

Promoting those two rules surfaced **3 genuinely-dead members**, all in test code — removed:
- `FacetRoleGuardTests.LegacyRoleNames` (unused `string[]` field)
- `FeedPagePaymentsTests.TenantIdValue` (unused field; `TenantGuid` it derived from is still used)
- `TelegramWebhookHealthCheckTests.MakeContext` (uncalled helper method)

Separately, one dead **component** was removed: **`SettingsDrum`** (+ its test) — no canon spec, explicitly
superseded by `SettingsShell` (#2132), referenced only in historical comments.

## Important caveat — "unreferenced component" ≠ dead in a canon-first codebase

A research pass initially flagged **7** unreferenced Razor components. Verification against `docs/ui`
showed **5 are ratified canon components with their own `docs/ui/components/<Name>/spec.md`** —
`FlowSpinner`, `FlowSkeleton`, `FlowLoadingScreen`, `NinGyoshoFavicon`, `DisciplinePicker` — built and
documented but **not yet wired into a page**. In FlowOS's ratify-before-wire workflow these are
*intentional*, not dead; deleting them would violate the canon-first discipline. This is why a naive
"unreferenced component → dead" guard is **not** adopted: it would fight the workflow with a high
false-positive rate. Only components with **no production use AND no canon spec** (like `SettingsDrum`)
are dead. One remaining case — `FlowChips` (no canon, recent, test-only) — is left for owner triage
(possible WIP) rather than removed.

## Documented gap — Razor/CSS dead code has no clean automated gate

There is no free off-the-shelf tool for dead Razor components or dead CSS classes, and a custom
"unreferenced component" guard is too noisy against the canon workflow (above). A **canon-aware** custom
guard is possible (flag only components with no production reference AND no `docs/ui/components/<Name>/`
spec AND no test), mirroring the existing CSS-guard pattern in
`tests/Architecture/FlowOS.Tests.Architecture/Web/` (`TokenAllowlistGuardTests`,
`FlowDataGridStylingGuardTests`, `ExternalCssImportGuardTests`) — but with only `SettingsDrum`/`FlowChips`
as current signal, its value is low today. Deferred; this note records the gap so it isn't silently left
uncovered. Prior-art CSS-custom-property orphan detection already exists via `TokenAllowlistGuardTests`.

## Local runs

`dotnet build FlowOS.sln -c Release` is the dead-code gate (CA1823/RCS1213 as errors via #2394). Locally,
`dotnet build FlowOS.sln -c Debug` surfaces the same as advisory warnings. Roslynator style/perf hints
remain available in-IDE and as suggestion-level build diagnostics.
