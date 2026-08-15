# Governance Operating Model

Trace ID: TRC-GOV-001
Related issues: #121 (Feature), #126 (this task), #119 (Epic)

---

## Purpose

Define the FlowOS governance operating model: the governance domains, ownership, metrics, automation responsibilities, and the boundary between human judgment and automated enforcement.

---

## Governance Domains

FlowOS governance is divided into five domains. Each domain has a defined owner role, a set of automated checks, and a set of human-owned decisions.

| Domain | Owner Role | Automated | Human-owned |
|--------|-----------|-----------|-------------|
| **Architecture** | Platform / Architecture team | Module boundary checks, dependency layer checks, tenant isolation checks, solution structure checks | ADR decisions, policy version approval, exception grants |
| **Process** | Platform / Engineering lead | PR body validation, issue metadata validation, label/milestone enforcement, relation repair detection | Priority triage, manual-only finding resolution, exception grants |
| **Traceability** | Platform / Architecture team | Trace ID presence checks, TRC-TBD detection, parent relation checks, Feature/Task field completeness | Assigning real trace IDs, updating the traceability matrix, resolving TRC-TBD |
| **Documentation** | Platform / Documentation owner | Documentation coverage gap detection, ADR staleness detection, doc-code alignment checks | Writing and reviewing docs, approving coverage gap resolutions |
| **Quality** | Platform / Engineering lead | Quality gate evaluation, release readiness evaluation, PR evidence generation | Release sign-off, manual-verification resolutions, skip justifications |

---

## Automation Roadmap

Governance checks are implemented progressively. Each row shows the check, its current automation level, and the target state.

> **Tooling migration note:** the standalone `flowos-github` CLI and `tools/FlowOS.Tools.GitHub/`
> were removed during the `flowos-ops` migration (see `docs/process/local-tooling-environment.md`).
> The rows below reflect the current `flowos` CLI (daemon-backed); where no direct command
> exists yet, the row says so explicitly rather than naming a dead command. See the
> `flowos-tooling` skill for the full command reference.

### Architecture Governance

| Check | Status | Implementation |
|-------|--------|---------------|
| Module boundary violations | ✅ Automated | `tests/Architecture/` — ARCH-001, ARCH-002 |
| Domain-has-no-infra dependency | ✅ Automated | `tests/Architecture/` — ARCH-003 |
| BuildingBlocks isolation | ✅ Automated | `tests/Architecture/` — ARCH-004 |
| Tenant `ITenantOwned` coverage | ✅ Automated | `tests/Architecture/` — ARCH-005 |
| No business logic in BuildingBlocks | ✅ Automated | `tests/Architecture/` — ARCH-006 |
| Evidence in PR body | ✅ Automated | `flowos pr validate <N>` — process guard |

### Process Governance

| Check | Status | Implementation |
|-------|--------|---------------|
| PR body required sections | ✅ Automated | `flowos pr validate <N>` |
| PR trace ID presence | ✅ Automated | `flowos pr validate <N>` |
| PR issue linkage | ✅ Automated | `flowos pr validate <N>` |
| Issue type/priority/milestone | ✅ Automated | `flowos audit <N>` |
| Issue parent relation | ✅ Automated | `flowos audit <N>` |
| Blocked issues detection | ✅ Automated | `flowos drift` |
| Open issues in closed milestones | ✅ Automated | `flowos drift` |
| Orphaned PRs | 🔲 Not yet implemented | manual review — `gh pr list` cross-checked against open issues |

### Traceability Governance

| Check | Status | Implementation |
|-------|--------|---------------|
| Trace ID presence | ✅ Automated | `flowos audit <N>` (per-issue) |
| TRC-TBD detection | ✅ Automated | `flowos audit <N>` (per-issue) |
| Feature missing Invariants field | ✅ Automated | `flowos audit <N>` (per-issue) |
| Feature missing Events field | ✅ Automated | `flowos audit <N>` (per-issue) |
| Task missing Command/Query scope | ✅ Automated | `flowos audit <N>` (per-issue) |
| Closed issue with no linked PR | 🔲 Not yet implemented | manual review |
| Missing parent relation | ✅ Automated | `flowos audit <N>` (per-issue) |
| Backlog-wide trace/governance drift | ✅ Automated | `flowos drift` |

### Documentation Governance

| Check | Status | Implementation |
|-------|--------|---------------|
| Traceability matrix coverage | 🔲 Planned | manual review — `docs/domain/traceability-matrix.md` |
| ADR staleness detection | 🔲 Planned | manual review |
| Doc-code alignment | 🔲 Planned | manual review (this is the doc-reduction wave's own job — see `docs/process/documentation-review-normalization-plan.md`) |

### Quality Governance

| Check | Status | Implementation |
|-------|--------|---------------|
| Release readiness evaluation | 🔲 Not yet implemented | manual — `flowos preplan` (drift/metrics/CI-health scan) + manual milestone review |
| Quality gate evaluation | ✅ Automated | daemon pipeline (`flowos/ci` check), `flowos pipeline run` |
| Delivery capacity calculation | ✅ Automated | `flowos metrics` |
| Delivery capacity forecast | 🔲 Not yet implemented | manual, informed by `flowos metrics` |
| Iteration planning | ✅ Automated | `flowos plan` |
| Project health dashboard | ✅ Automated | `.tmp/flowos/reports/<owner>-<name>/project-health.md`, weekly (`ProjectReportScheduler`, flowos-ops#550) — the `docs/reports/` copy is a retired stub, not regenerated |

---

## Governance Metrics

Metrics are derived from governance check outputs and daemon-maintained project health reports —
see `.tmp/flowos/reports/<owner>-<name>/project-health.md` (weekly, `ProjectReportScheduler`;
`flowos report generate` on demand) rather than a manual export command. The `docs/reports/` copy
is a retired stub and does not update.

### Health Metrics

| Metric | Source | Target |
|--------|--------|--------|
| Open critical/warning findings | `flowos drift`, `flowos audit <N>` | 0 at all times |
| Health verdict | `.tmp/flowos/reports/<owner>-<name>/project-health.md` | `Healthy` on `main` |
| Issues in closed milestones | `flowos drift` | 0 at all times |
| Orphaned PRs | manual review (not yet automated) | 0 before release |

### Traceability Metrics

| Metric | Source | Target |
|--------|--------|--------|
| TRC-TBD count | `flowos audit <N>` (per-issue) | 0 before milestone close |
| Missing trace IDs | `flowos audit <N>` (per-issue) | 0 for all Feature/Task/Bug |
| Feature missing invariants | `flowos audit <N>` (per-issue) | 0 before milestone close |
| Closed issues with no PR | manual review (not yet automated) | 0 (advisory) |

### Quality Metrics

| Metric | Source | Target |
|--------|--------|--------|
| Release readiness verdict | manual milestone review + `flowos preplan` | `Ready` to close milestone |
| Open blocking issues | `flowos drift` | 0 |
| Drift error count | `flowos drift` | 0 blocking |

### Delivery Metrics

| Metric | Source | Target |
|--------|--------|--------|
| Available capacity / completed velocity | `flowos metrics` | Tracked per iteration |
| Forecast confidence | manual, informed by `flowos metrics` (no forecast command yet) | Monitored for trend |

---

## AI Responsibilities

AI agents (Claude Code, Codex, future agents) operate within these governance boundaries:

**Automated — AI may act without human confirmation:**
- Run `flowos drift`, `flowos audit <N>`, `flowos report generate` (reads `.tmp/flowos/reports/<owner>-<name>/project-health.md` — the live artifact; `docs/reports/project-health.md` is a retired stub that never updates) to check governance state
- Propose trace ID assignments based on the traceability matrix
- Propose issue body updates to resolve TRC-TBD (dry-run / PR only)
- Generate PR body drafts via `flowos issue finish` / `flowos pr open`
- Run architecture tests and report violations

**Requires human confirmation before acting:**
- Any mutation to GitHub issues, PRs, labels, or milestones (must follow `--confirm` protocol)
- Any change to governance policy definitions or enforcement levels
- Any `ManualOnly` governance finding resolution
- Skip justifications for quality gates
- Exception grants for architecture rule violations

**Human-owned — AI must not act:**
- ADR creation and approval
- Trace ID assignment to the canonical traceability matrix (AI proposes, human approves)
- Release sign-off verdicts
- Priority triage and milestone assignment decisions
- Governance policy version publishing

---

## Human Responsibilities

| Responsibility | Owner | Trigger |
|----------------|-------|---------|
| Review and merge governance PRs | Engineering lead | PR opened by AI or tooling |
| Assign real trace IDs to TRC-TBD issues | Architecture team | `flowos audit <N>` finding |
| Update `docs/domain/traceability-matrix.md` | Architecture team | New workflow or domain event added |
| Resolve `ManualOnly` governance findings | Engineering lead | `flowos drift` or `flowos audit <N>` finding |
| Approve ADRs for architecture exceptions | Architecture team | New exception grant requested |
| Release sign-off | Engineering lead | Manual milestone review (no automated `NeedsReview` verdict yet) |
| Policy version approval | Architecture team | New governance policy version proposed |

---

## Governance Cadence

| Cadence | Activity | Automation |
|---------|----------|-----------|
| Per PR | PR body validation, architecture tests, process guard | Daemon pipeline — `flowos/ci` check |
| Per issue event | Issue metadata validation, project sync | Daemon (`flowos sync`, polls GitHub every 60s) |
| Daily | GitHub state snapshot | Daemon — `.tmp/flowos/state/github-state.json` |
| Weekly | Project health / current iteration report | Daemon — `ProjectReportScheduler` → `.tmp/flowos/reports/<owner>-<name>/{project-health,current-iteration}.md` (flowos-ops#550) |
| Per milestone close | Release readiness review, backlog drift check | Manual milestone review + `flowos drift` |
| Per iteration start | Capacity check, iteration planning | `flowos metrics` + `flowos plan` |

---

## Governance Tooling Reference

Governance automation runs through the `flowos` CLI (daemon-backed), not GitHub Actions —
deployment and CI are tool-driven per AGENTS.md. `.github/workflows/` is empty; none of the
governance checks below run as GitHub Actions.

| Command | Domain | Output |
|---------|--------|--------|
| `flowos audit <N>` | Traceability / Process (per-issue) | Governance readiness for one issue |
| `flowos drift` | Process / Traceability (backlog-wide) | Backlog drift report |
| `flowos pr validate <N>` | Process | PR body/traceability validation |
| `flowos metrics` | Delivery | Development flow metrics |
| `flowos plan` | Delivery | Planning commands (iteration candidates) |
| `flowos preplan` | Quality | Pre-planning scan — drift, metrics, TODO markers, CI health |
| `flowos report generate` | Process / Documentation | Regenerate `.tmp/flowos/reports/<owner>-<name>/{project-health,current-iteration}.md` on demand (flowos-ops#550) |

See the `flowos-tooling` skill for the full command reference and config-files source-of-truth.
