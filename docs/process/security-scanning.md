# Automated Security Scanning — SAST / SCA (#2395)

Trace ID: TRC-PROC-QUALITY-001

Research into free/OSS "Veracode/AppScan-class" scanning, and what FlowOS adopts. Baseline: 2026-07-11.

## Summary

- **SCA (dependency vulnerabilities) — adopted, two layers:** GitHub **Dependabot** (standing, scheduled,
  GitHub Advisory DB) + an on-demand **`./dev.ps1 security`** target (`dotnet list package --vulnerable`).
- **SAST (code analysis) — baseline already in place, extended path documented:** the NETAnalyzers
  **Security** category already runs in-build at `warning` and is now gated by the #2394 Release
  warnings-as-errors rule. Deeper commercial-class SAST is the one place where the *free* landscape is
  genuinely limited for a **private** repo — documented honestly below rather than force-fit.

## SCA — adopted

### Real run (baseline)
`dotnet list FlowOS.sln package --vulnerable --include-transitive` → **0 vulnerable packages** across all
~100 projects. One **deprecated** package: `xunit 2.9.3` (Legacy → xunit.v3) — not a vulnerability; the
v2→v3 migration is a separate, larger follow-up, not in this task's scope.

### What's wired
1. **`.github/dependabot.yml`** — NuGet (via Central Package Management, `Directory.Packages.props`) +
   GitHub Actions ecosystems, weekly. Dependabot cross-references the dependency graph against the GitHub
   Advisory DB and opens PRs for vulnerable/outdated packages, which run through the daemon CI like any
   PR. Free on private repos. Minor/patch bumps are grouped to limit noise; **security** updates always
   open their own PR. This is the *standing scheduled* SCA.
2. **`./dev.ps1 security`** — on-demand/local `dotnet list package --vulnerable` scan. Non-blocking by
   default (repo convention); `FLOWOS_HOOK_SECURITY=1` makes it fail on findings, so it can back a gate.

> Also enable GitHub's repo-level **Dependabot alerts + security updates** (Settings → Code security) —
> that surfaces advisories and auto-PRs security fixes independently of `dependabot.yml`'s version-update
> config. It's a repo setting, not a committed file.

## SAST — landscape and decision

| Option | Free? | Fit |
|---|---|---|
| **NETAnalyzers Security rules** (CA2100, CA3xxx, CA5xxx…) | yes, in-tree | **Already adopted.** `.editorconfig` sets `category-Security.severity = warning`; they run in-build and are now gated by #2394 (Release warnings-as-errors). This is the in-build SAST baseline. |
| **Semgrep OSS** | yes (external CLI) | Viable deeper SAST (C# rulesets). External tool, not in-build; best as an occasional/CI scan, not a per-commit gate. Recommended as the next step if the CA baseline proves insufficient. |
| **GitHub CodeQL** | **not free here** | Code scanning is free for **public** repos; on a **private** repo it requires GitHub Advanced Security (paid). This is the honest gap versus "Veracode/AppScan-class" free tooling — no free CodeQL-grade dataflow SAST for a private repo. |
| **SecurityCodeScan** (Roslyn analyzer) | yes | An in-build SAST analyzer, but adding it under the #2394 gate means every finding becomes a build error to triage up-front; deferred to avoid a large unscoped cleanup — evaluate with a real run first. |

**Decision:** the CA Security-category analyzers (in-build, gated) are the adopted SAST baseline now; a
deeper dedicated SAST (Semgrep OSS scan, or SecurityCodeScan after a triaged run) is the documented next
step, not force-fit in this pass. CodeQL is explicitly noted as unavailable-free for the private repo so
the gap isn't silently assumed covered.

## Net posture after #2395

- Vulnerable dependencies: scanned continuously (Dependabot) + on demand (`dev.ps1 security`); currently 0.
- In-build SAST: NETAnalyzers Security rules at `warning`, gated red in CI via #2394.
- Documented gaps/follow-ups: free CodeQL-class SAST unavailable on the private repo; xunit v2 deprecation;
  optional deeper SAST (Semgrep/SecurityCodeScan) if the baseline proves thin.
