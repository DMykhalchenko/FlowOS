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

### Architecture Governance

| Check | Status | Implementation |
|-------|--------|---------------|
| Module boundary violations | ✅ Automated | `tests/Architecture/` — ARCH-001, ARCH-002 |
| Domain-has-no-infra dependency | ✅ Automated | `tests/Architecture/` — ARCH-003 |
| BuildingBlocks isolation | ✅ Automated | `tests/Architecture/` — ARCH-004 |
| Tenant `ITenantOwned` coverage | ✅ Automated | `tests/Architecture/` — ARCH-005 |
| No business logic in BuildingBlocks | ✅ Automated | `tests/Architecture/` — ARCH-006 |
| Evidence in PR body | ✅ Automated | `flowos-github pr validate` — process guard |

### Process Governance

| Check | Status | Implementation |
|-------|--------|---------------|
| PR body required sections | ✅ Automated | `flowos-github pr validate` |
| PR trace ID presence | ✅ Automated | `flowos-github pr validate` |
| PR issue linkage | ✅ Automated | `flowos-github pr validate` |
| Issue type/priority/milestone | ✅ Automated | `flowos-github issue audit` |
| Issue parent relation | ✅ Automated | `flowos-github health report` — MissingParent |
| Blocked issues detection | ✅ Automated | `flowos-github health report` — Blocked |
| Open issues in closed milestones | ✅ Automated | `flowos-github health report` — IssueInClosedMilestone |
| Orphaned PRs | ✅ Automated | `flowos-github health report` — OrphanedPR |

### Traceability Governance

| Check | Status | Implementation |
|-------|--------|---------------|
| Trace ID presence | ✅ Automated | `flowos-github trace audit` — TRACE-001 |
| TRC-TBD detection | ✅ Automated | `flowos-github trace audit` — TRACE-002 |
| Feature missing Invariants field | ✅ Automated | `flowos-github trace audit` — TRACE-004 |
| Feature missing Events field | ✅ Automated | `flowos-github trace audit` — TRACE-005 |
| Task missing Command/Query scope | ✅ Automated | `flowos-github trace audit` — TRACE-006 |
| Closed issue with no linked PR | ✅ Automated | `flowos-github trace audit` — TRACE-007 |
| Missing parent relation | ✅ Automated | `flowos-github trace audit` — TRACE-003 |

### Documentation Governance

| Check | Status | Implementation |
|-------|--------|---------------|
| Traceability matrix coverage | 🔲 Planned | `flowos-github trace audit` (partial) — #130 |
| ADR staleness detection | 🔲 Planned | #130 |
| Doc-code alignment | 🔲 Planned | #130 |

### Quality Governance

| Check | Status | Implementation |
|-------|--------|---------------|
| Release readiness evaluation | ✅ Automated | `flowos-github release evaluate` |
| Quality gate evaluation | ✅ Automated | `flowos-github quality evaluate` |
| Delivery capacity calculation | ✅ Automated | `flowos-github capacity calculate` |
| Delivery capacity forecast | ✅ Automated | `flowos-github capacity forecast` |
| Iteration planning | ✅ Automated | `flowos-github iteration plan` |
| Project health dashboard | ✅ Automated | `flowos-github health report` + weekly CI workflow |

---

## Governance Metrics

Metrics are derived from governance check outputs and project health reports. They are produced by `flowos-github` commands consuming state snapshots — not from live GitHub API calls.

### Health Metrics (from `health report`)

| Metric | Source | Target |
|--------|--------|--------|
| Open critical findings | `health report` — `CriticalCount` | 0 at all times |
| Open warning findings | `health report` — `WarningCount` | 0 before milestone close |
| Health verdict | `health report` — `Verdict` | `Healthy` on `main` |
| Issues in closed milestones | `health report` — `IssuesInClosedMilestones` | 0 at all times |
| Orphaned PRs | `health report` — `OrphanedPullRequests` | 0 before release |

### Traceability Metrics (from `trace audit`)

| Metric | Source | Target |
|--------|--------|--------|
| TRC-TBD count | `trace audit` — TRACE-002 | 0 before milestone close |
| Missing trace IDs | `trace audit` — TRACE-001 | 0 for all Feature/Task/Bug |
| Feature missing invariants | `trace audit` — TRACE-004 | 0 before milestone close |
| Closed issues with no PR | `trace audit` — TRACE-007 | 0 (advisory) |

### Quality Metrics (from `release evaluate`)

| Metric | Source | Target |
|--------|--------|--------|
| Release readiness verdict | `release evaluate` — `Verdict` | `Ready` to close milestone |
| Open blocking issues | `release evaluate` — blocking count | 0 |
| Drift error count | `release evaluate` + `drift detect` | 0 blocking |

### Delivery Metrics (from `capacity calculate`)

| Metric | Source | Target |
|--------|--------|--------|
| Available capacity (points) | `capacity calculate` — `AvailablePoints` | Tracked per iteration |
| Completed velocity | `capacity calculate` — `CompletedPoints` | Tracked per iteration |
| Forecast confidence | `capacity forecast` | Monitored for trend |

---

## AI Responsibilities

AI agents (Claude Code, Codex, future agents) operate within these governance boundaries:

**Automated — AI may act without human confirmation:**
- Run `flowos-github health report`, `trace audit`, `release evaluate` to read governance state
- Propose trace ID assignments based on the traceability matrix
- Propose issue body updates to resolve TRC-TBD (dry-run / PR only)
- Generate PR body drafts via `flowos-github work finish`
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
| Assign real trace IDs to TRC-TBD issues | Architecture team | `trace audit` TRACE-002 finding |
| Update `docs/domain/traceability-matrix.md` | Architecture team | New workflow or domain event added |
| Resolve `ManualOnly` governance findings | Engineering lead | `health report` or `trace audit` finding |
| Approve ADRs for architecture exceptions | Architecture team | New exception grant requested |
| Release sign-off | Engineering lead | `release evaluate` returns `NeedsReview` |
| Policy version approval | Architecture team | New governance policy version proposed |

---

## Governance Cadence

| Cadence | Activity | Automation |
|---------|----------|-----------|
| Per PR | PR body validation, architecture tests, process guard | CI — `pr-ci.yml` |
| Per issue event | Issue metadata validation, project sync | CI — `issue-process.yml` |
| Weekly (Monday 08:00 UTC) | Project health report | CI — `flowos-governance-health.yml` |
| Per milestone close | Release readiness evaluation, trace audit | Manual — `release evaluate` + `trace audit` |
| Per iteration start | Capacity calculation, iteration planning | Manual — `capacity calculate` + `iteration plan` |

---

## Governance Tooling Reference

All governance automation runs through `flowos-github`. Governance commands consume state snapshots and produce reports — they do not issue live GitHub API mutations unless explicitly confirmed.

| Command | Domain | Output |
|---------|--------|--------|
| `flowos-github health report --snapshot <path>` | Process | Markdown + JSON health dashboard |
| `flowos-github trace audit --snapshot <path>` | Traceability | Markdown + JSON trace coverage report |
| `flowos-github release evaluate --snapshot <path> --milestone <name>` | Quality | Release readiness verdict |
| `flowos-github quality evaluate` | Quality | Quality gate verdict |
| `flowos-github drift detect` | Process | Backlog drift report |
| `flowos-github capacity calculate --snapshot <path>` | Delivery | Capacity point summary |
| `flowos-github capacity forecast --snapshot <path> --iterations <N>` | Delivery | Multi-iteration forecast |
| `flowos-github iteration plan --snapshot <path> --capacity <N>` | Delivery | Ranked iteration candidate list |

See `AGENTS.md` → Tooling for full command reference and usage guidance.
