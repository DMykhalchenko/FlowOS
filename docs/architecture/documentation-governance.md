# Documentation Governance

Trace ID: TRC-GOV-003
Related issues: #130 (Feature), #119 (Epic)

---

## Purpose

Define how FlowOS documentation stays synchronised with architecture, process, and implementation changes through governance checks. Covers coverage evaluation, drift detection, ADR governance, documentation readiness, and how documentation evidence participates in release readiness.

---

## Governing Principles

1. **Documentation updates are part of the Definition of Done.** Any change to architecture, behaviour, contracts, or policies must include a corresponding documentation update in the same PR.
2. **Docs are a projection of the domain.** If code and docs diverge, the domain doc is stale — not the code. Update docs to match reality; never comment out or defer doc updates.
3. **The context index is the discovery layer.** `.tmp/flowos/context-index/flowos-context-guide.md` is rebuilt on every commit. AI agents must read it at the start of every session instead of exploring folders.
4. **ADRs are immutable once accepted.** A decision recorded in `docs/domain/decision-log.md` is superseded by a new entry, never edited in place.

---

## Documentation Coverage Evaluation

Coverage evaluation checks whether the current repository state has documentation for all defined workflows, bounded contexts, and domain concepts.

### Coverage dimensions

| Dimension | Source of truth | Check |
|-----------|----------------|-------|
| Bounded context has a doc entry | `docs/domain/bounded-contexts.md` | Every module in `src/Modules/` has a corresponding bounded context entry |
| Workflow has a trace entry | `docs/domain/traceability-matrix.md` | Every workflow referenced in issue bodies has a `TRC-*` row |
| Domain events are documented | `docs/domain/events.md` | Events referenced in `Events Affected:` fields exist in the events doc |
| Commands/queries are documented | `docs/domain/commands-and-queries.md` | Commands referenced in `Command/Query Scope:` fields exist in the CQS doc |
| Invariants are documented | `docs/domain/invariants.md` | Invariants referenced in `Invariants Covered:` fields exist in the invariants doc |
| Architecture decisions are recorded | `docs/domain/decision-log.md` | ADRs exist for non-obvious architectural choices |

### Current automation

| Check | Tool | Status |
|-------|------|--------|
| Trace ID coverage | `flowos-github trace audit` — TRACE-001, TRACE-002 | ✅ Automated |
| Feature field completeness | `flowos-github trace audit` — TRACE-004, TRACE-005 | ✅ Automated |
| Task field completeness | `flowos-github trace audit` — TRACE-006 | ✅ Automated |
| Context index freshness | Pre-commit hook (`flowos-context index build`) | ✅ Automated |
| Bounded context coverage | Manual review | 🔲 Planned |
| Events/commands/invariants cross-reference | Manual review | 🔲 Planned |

---

## Documentation Drift Detection

Documentation drift occurs when implementation diverges from the documented design without a corresponding doc update. Common forms:

| Drift type | Example | Detection |
|------------|---------|-----------|
| Stale bounded context | Module removed from `src/Modules/` but still in `bounded-contexts.md` | Manual review at milestone close |
| Missing trace entry | New workflow added to issues without a `TRC-*` row | `flowos-github trace audit` — TRACE-001 |
| Stale command/event reference | Command renamed in code but `commands-and-queries.md` not updated | Manual review |
| ADR superseded without new entry | Architecture decision changed without a superseding ADR | Manual review |
| Context index stale | Committed doc not reflected in context guide | Pre-commit hook (rebuilds on every commit) |

### Drift resolution workflow

1. Identify drift via `flowos-github trace audit` or manual milestone-close review
2. Create a documentation-only PR — no code changes in the same PR unless tightly coupled
3. PR body must include `Trace IDs:` referencing the relevant `TRC-*` entry
4. Reviewer verifies that the updated doc matches the current implementation, not a future plan

---

## ADR Governance

Architecture Decision Records live in `docs/domain/decision-log.md`.

### When an ADR is required

- Choosing between two viable architectural approaches with significant tradeoffs
- Deviating from an `AGENTS.md` or `CLAUDE.md` architectural rule (requires explicit justification)
- Introducing a cross-module contract that is not mediated by domain events
- Choosing a persistence, eventing, or tenancy strategy that differs from the default
- Granting an exception to an architecture governance rule (see `docs/architecture/architecture-governance-domain-model.md`)

### ADR format (entry in `decision-log.md`)

```
## DEC-NNN — <Short title>

**Status:** Accepted | Superseded by DEC-NNN | Under Review
**Date:** YYYY-MM-DD
**Context:** <Why this decision was needed>
**Decision:** <What was decided>
**Consequences:** <What changes as a result>
**Supersedes:** DEC-NNN (if applicable)
```

### ADR lifecycle rules

- Accepted ADRs are never edited — create a superseding entry instead
- Superseded ADRs remain in the log with `Status: Superseded by DEC-NNN`
- An ADR under review must be resolved before the milestone that depends on it closes

---

## Documentation Readiness

Documentation readiness is a pre-condition for milestone close. The following checks are applied at milestone-close review:

| Check | Gate level | Tool |
|-------|-----------|------|
| No TRC-TBD trace IDs on milestone issues | Blocking | `flowos-github release evaluate` — Gate 2 |
| All milestone Feature issues have `Invariants Covered:` | Warning | `flowos-github trace audit` — TRACE-004 |
| All milestone Feature issues have `Events Affected:` | Warning | `flowos-github trace audit` — TRACE-005 |
| All milestone Task issues have `Command/Query Scope:` | Warning | `flowos-github trace audit` — TRACE-006 |
| Context index rebuilt and valid | Blocking (pre-commit) | Pre-commit hook |
| Docs updated for changed architecture/behaviour | Human review | PR review checklist |

---

## Documentation Evidence in Release Readiness

Documentation readiness feeds into the release quality gate via `flowos-github quality evaluate`:

1. `flowos-github trace audit` produces a trace coverage report — TRC-TBD count and missing-field counts become warnings in the release readiness report
2. `flowos-github release evaluate` includes `NoTrcTbdTraceIds` as a blocking gate — a non-zero TRC-TBD count blocks `Ready` verdict
3. `flowos-github quality evaluate` consumes the release readiness report — documentation gaps escalate to `Warning` or `Failed` at the quality gate level

For a milestone to reach `Ready`:
- All `TRC-TBD` must be resolved → trace IDs assigned and matrix updated
- No open issues remain in the milestone
- Documentation PRs for architecture/behaviour changes are merged before the milestone closes

---

## File Map

| Document | Purpose |
|----------|---------|
| `docs/domain/bounded-contexts.md` | Bounded context definitions — one entry per module |
| `docs/domain/workflows.md` | Business workflow descriptions |
| `docs/domain/traceability-matrix.md` | Trace ID registry — TRC-* rows linking workflows to invariants, commands, events |
| `docs/domain/traceability-coverage-model.md` | Trace audit rules and release validation spec |
| `docs/domain/events.md` | Domain event catalogue |
| `docs/domain/commands-and-queries.md` | Command and query catalogue |
| `docs/domain/invariants.md` | Invariant catalogue |
| `docs/domain/decision-log.md` | Architecture Decision Records |
| `docs/architecture/*.md` | Architecture specs (layering, tenancy, persistence, security, etc.) |
| `docs/process/*.md` | Process specs (SDLC, context routing, PM workflows) |
| `docs/ai/*.md` | AI agent workflows and constraints |
| `docs/README.md` | Documentation discovery map |
| `.tmp/flowos/context-index/flowos-context-guide.md` | Pre-computed ranked doc map — read at session start |
