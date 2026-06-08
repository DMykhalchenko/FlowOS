# AI-Assisted Planning and Delivery

Trace ID: TRC-GOV-005
Related issues: #132 (Feature), #138 (backlog refinement task), #119 (Epic)

---

## Purpose

Define the AI-assisted planning workflows available in FlowOS: backlog refinement, feature decomposition, dependency analysis, risk detection, and delivery forecasting. All AI outputs must preserve FlowOS traceability and governance requirements.

This document is the specification for how AI agents (Claude Code and similar) participate in planning activities. It does not define new tooling — it defines the rules and workflows under which existing tools and AI capabilities are combined.

---

## Governing Principles

1. **AI proposes, humans decide.** AI output is a recommendation, not an action. Every planning output requires human review before it affects GitHub state.
2. **Traceability is non-negotiable.** Any issue, PR body, or planning artefact produced with AI assistance must carry valid trace IDs, parent relations, and required metadata before being committed to GitHub.
3. **Snapshot-first.** All AI planning that reads GitHub state must consume a `flowos-github state export` snapshot — never issue raw GitHub GraphQL queries.
4. **Governance constraints are invariants.** AI may not bypass the `--confirm` protocol, skip `work start`/`work finish`, or create issues/PRs outside `flowos-github` tooling.
5. **Audit trail.** Every AI-assisted planning session that produces GitHub mutations must leave a PR or commit that is traceable to the originating issue.

---

## 1. Backlog Refinement

Documented in full in `[Task] Implement AI-assisted backlog refinement` (#138). Summary:

**Workflow:**
1. Export a fresh snapshot: `flowos-github state export --out <path> --project "FlowOS Roadmap"`
2. Run `flowos-github health report` and `flowos-github trace audit` to identify readiness gaps
3. AI reviews open issues against readiness criteria (type label, priority, milestone, parent relation, trace ID)
4. AI proposes body updates, label additions, or milestone assignments as a dry-run diff
5. Human reviews and approves — mutations applied via `flowos-github issue normalize --issue <N>` or manual edit
6. Re-run health report to verify `Healthy` verdict before proceeding

**Governance constraints:**
- AI must not move issues to `Ready` without all required fields present
- Trace IDs must be real entries from `docs/domain/traceability-matrix.md`, not invented
- Priority labels follow the taxonomy in `tools/FlowOS.Tools.GitHub/Defaults/`

**Human review checkpoint:** Issue list proposed by AI must be reviewed before any `--confirm` mutations.

---

## 2. Feature Decomposition

Feature decomposition is the process of breaking a Feature issue into Task issues that together satisfy the Feature's acceptance criteria.

**Workflow:**
1. Read the Feature issue body (via `.tmp/flowos/work-context/<N>.json` or `gh issue view`)
2. Read the relevant bounded context docs: `docs/domain/bounded-contexts.md`, `docs/domain/workflows.md`, domain model docs
3. AI identifies implementation tasks by walking the acceptance criteria and matching to domain layers (Domain → Application → Infrastructure → UI)
4. AI drafts Task issue bodies following `.github/ISSUE_TEMPLATE/task.yml` — including `Trace IDs:`, `Command/Query Scope:`, `Parent relation:`, milestone, and labels
5. Human reviews the task list and bodies
6. Tasks created via `flowos-github issue create` (never `gh issue create`)

**Decomposition rules:**
- One task per domain layer when layers require separate implementation work
- Infrastructure tasks (EF migrations, repository impl) are separate from domain tasks
- Each task must reference the parent Feature with `Parent relation: #<N>`
- Trace IDs on tasks must match or refine the Feature's trace ID — never introduce new TRC-TBDs
- Tasks inherit the Feature's `domain:*` label and milestone

**Human review checkpoint:** Full task list reviewed and approved before any `flowos-github issue create` calls.

---

## 3. Dependency Analysis

Dependency analysis identifies which issues must be completed before others can begin, and which cross-module or cross-layer dependencies exist in the planned work.

**Workflow:**
1. Export a snapshot with `flowos-github state export`
2. AI reads `snapshot.Relations` to build the parent–child hierarchy
3. AI reads issue bodies for `Invariants Covered:` and `Events Affected:` fields to identify cross-module event dependencies
4. AI reads `docs/domain/context-map.md` and `docs/domain/events.md` to validate event chains
5. AI produces a dependency report: blocking issues, shared event consumers, and cross-module contracts that must be stable before dependent work starts
6. Human uses the report to sequence the iteration plan

**Output format (markdown):**

```
## Dependency Report — <milestone>

### Blocking chains
- #N must complete before #M (shared event: <EventName>)
- #N must complete before #M (shared invariant: INV-<DOMAIN>-<NNN>)

### Cross-module contracts at risk
- Module A → Module B via <EventName> — both have open issues this iteration

### Safe to start in parallel
- #N, #M, #P — no shared invariants or events
```

**Constraints:**
- AI must not infer dependencies that are not evidenced in issue bodies, domain docs, or relations
- Speculative dependencies are flagged as `advisory` in the report, not blocking

---

## 4. Risk Detection

Risk detection identifies issues or iteration plans that carry elevated delivery risk based on observable signals in the snapshot and repository state.

**Risk signals (evaluated automatically):**

| Signal | Source | Risk level |
|--------|--------|------------|
| Issue has `status:blocked` | `snapshot.Issues.Labels` | High |
| Issue has no parent relation | `health report` — MissingParent | High |
| Issue has TRC-TBD trace ID | `trace audit` — TRACE-002 | High |
| Issue is in a closed milestone | `health report` — IssueInClosedMilestone | High |
| Feature has no `Invariants Covered:` | `trace audit` — TRACE-004 | Medium |
| Issue assigned to iteration without size | `capacity calculate` — missing size default | Medium |
| Orphaned PR (no linked issue) | `health report` — OrphanedPR | Medium |
| Task with no `Command/Query Scope:` | `trace audit` — TRACE-006 | Low |

**Workflow:**
1. Run `flowos-github health report` and `flowos-github trace audit` on a fresh snapshot
2. Run `flowos-github release evaluate --milestone <name>` for milestone-level risk
3. AI synthesises the combined findings into a risk summary ranked by severity
4. Human reviews the risk summary before finalising the iteration plan

**Output format:**

```
## Risk Summary — <milestone or iteration>

### High risk (must resolve before iteration start)
- #N: blocked — unblock or descope
- #M: TRC-TBD — assign real trace ID

### Medium risk (resolve within iteration)
- #P: no size — assign size before capacity calculation
- #Q: Feature missing Invariants Covered

### Low risk (monitor)
- #R: Task missing Command/Query Scope
```

---

## 5. Roadmap and Delivery Forecasting

Delivery forecasting uses snapshot-derived capacity data to project future delivery bandwidth and milestone completion confidence.

**Commands:**

```sh
# Export fresh snapshot (required before any forecast)
flowos-github state export --out .tmp/flowos/state/github-state.json --project "FlowOS Roadmap"

# Current iteration capacity
flowos-github capacity calculate --snapshot .tmp/flowos/state/github-state.json \
  --out .tmp/flowos/reports/capacity.json

# Multi-iteration forecast (N = number of iterations ahead)
flowos-github capacity forecast --snapshot .tmp/flowos/state/github-state.json \
  --iterations 3 --out .tmp/flowos/reports/forecast.json

# Ranked iteration candidate list
flowos-github iteration candidates --snapshot .tmp/flowos/state/github-state.json \
  --out .tmp/flowos/reports/candidates.json

# Full iteration plan for capacity N
flowos-github iteration plan --snapshot .tmp/flowos/state/github-state.json \
  --capacity <N> --out .tmp/flowos/reports/iteration-plan.json
```

**AI role in forecasting:**
- AI reads capacity and forecast outputs and produces a plain-language summary
- AI flags when projected capacity is insufficient for the milestone scope
- AI recommends descoping candidates (lowest-priority, no blockers, no dependents)
- AI does not autonomously reassign milestones or close issues

**Capacity units:** size points — XS=1, S=2, M=3, L=5, XL=8. Missing size defaults to M=3 with a warning logged in the capacity report.

**Forecast interpretation:**

| Forecast confidence | Meaning |
|--------------------|---------|
| High (< 10% variance) | Scope is stable, sizing is complete, no blocked issues |
| Medium (10–25% variance) | Some unsized issues or minor blockers present |
| Low (> 25% variance) | Significant unsized scope or multiple blockers — plan needs review |

---

## 6. Traceability and Governance Preservation

All AI-assisted planning outputs must satisfy these invariants before any GitHub mutation is made:

| Invariant | Check |
|-----------|-------|
| Every new issue has a `type:*` label | Required by `flowos-github issue create` |
| Every new issue has a `priority:P*` label | Required by `flowos-github issue create` |
| Every new issue has a milestone | Required by `flowos-github issue create` |
| Every Feature/Task/Bug has a `Parent relation: #N` | Verified by `flowos-github issue audit` |
| Every issue has a valid `Trace IDs:` (not TRC-TBD) | Verified by `flowos-github trace audit` |
| Every Feature has `Invariants Covered:` and `Events Affected:` | Verified by `flowos-github trace audit` — TRACE-004, TRACE-005 |
| Every Task has `Command/Query Scope:` | Verified by `flowos-github trace audit` — TRACE-006 |
| No issue is created via `gh issue create` or MCP write tools | Enforced by process rule — creates go through `flowos-github` only |
| No PR is opened without `flowos-github work finish` or `pr open` | Enforced by process rule |

**Pre-planning checklist (AI must run before proposing any plan):**

```sh
flowos-github state export --out .tmp/flowos/state/github-state.json --project "FlowOS Roadmap"
flowos-github health report --snapshot .tmp/flowos/state/github-state.json
flowos-github trace audit  --snapshot .tmp/flowos/state/github-state.json
```

Both reports must show zero blocking findings before an iteration plan is proposed or assigned.

---

## Human Review Checkpoints

| Activity | Checkpoint |
|----------|-----------|
| Backlog refinement proposals | Review issue diff list before any `--confirm` |
| Feature decomposition | Review full task list and bodies before `issue create` |
| Dependency report | Review before finalising iteration sequence |
| Risk summary | Review before iteration start sign-off |
| Iteration plan | Review candidates and capacity before `iteration assign --confirm` |
| Delivery forecast | Review before milestone scope decisions |
| Any governance mutation | Review dry-run output before `--confirm` |
