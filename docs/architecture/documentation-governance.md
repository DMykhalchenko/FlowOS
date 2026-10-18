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
| Trace ID coverage | `flowos audit <N>` (per-issue) | ✅ Automated |
| Feature field completeness | `flowos audit <N>` (per-issue) | ✅ Automated |
| Task field completeness | `flowos audit <N>` (per-issue) | ✅ Automated |
| Context index freshness | Pre-commit hook (`flowos context rebuild`) | ✅ Automated |
| Bounded context coverage | Manual review | 🔲 Planned |
| Events/commands/invariants cross-reference | Manual review | 🔲 Planned |

---

## Documentation Drift Detection

Documentation drift occurs when implementation diverges from the documented design without a corresponding doc update. Common forms:

| Drift type | Example | Detection |
|------------|---------|-----------|
| Stale bounded context | Module removed from `src/Modules/` but still in `bounded-contexts.md` | Manual review at milestone close |
| Missing trace entry | New workflow added to issues without a `TRC-*` row | `flowos audit <N>` (per-issue) |
| Stale command/event reference | Command renamed in code but `commands-and-queries.md` not updated | Manual review |
| ADR superseded without new entry | Architecture decision changed without a superseding ADR | Manual review |
| **Superseded decision still cited as current** | `SubscriptionPlan.cs` describes DEC-088's three tiers after DEC-093 replaced them with one | ✅ `scripts/tooling/superseded-dec-check.ps1` |
| Context index stale | Committed doc not reflected in context guide | Pre-commit hook (rebuilds on every commit) |

### What was adopted and what was declined (#4852, 2026-08-31)

This section exists because the table above assigned most drift to "manual review at milestone
close", and that cadence cannot hold against the rate the project actually moves — **656 issues
closed in August 2026 alone**. #4852 measured four standing contradictions between docs and code,
fixed them, and then asked the question the fix does not answer: is there anything cheaper than
milestone review that would have caught them?

**Adopted — the superseded-decision reference sweep** (`scripts/tooling/superseded-dec-check.ps1`).

A file cites DEC-A; the log says DEC-A was superseded by DEC-B; the file never mentions DEC-B. That
is a pure reference question with no judgement in it, which is why it can be automated when the
general problem cannot. It matters more than its narrowness suggests: **a supersession is the exact
moment when every file quoting the old decision becomes wrong at once, silently, and nobody holds a
list of them.**

Measured on the pre-fix tree, with a control:

| | |
|---|---|
| Flagged | 10 files across `docs/`, domain code and tests |
| Real drift | 9 — the whole `DEC-088 → DEC-093` family (7 files) plus `DEC-025 → DEC-027` and `DEC-082 → DEC-093` |
| False positives | 1 — a historical session log naming DEC-082 as the log's then-highest number; cleared by one annotating sentence |
| Correctly **not** flagged (the control) | `PricingCatalogueOptions.cs`, `PricingPageTests.cs` — both cite DEC-088 and both narrate the correction; an instrument that cannot say "no" is not evidence |
| Found by manual milestone review over the same period | **1 of the 9** — the one named in #4852 |

The 1-of-9 ratio is the argument. Manual review did not fail through carelessness; it found the
instance somebody happened to be standing in front of.

**Not wired as a blocking gate, deliberately.** Run it in the drift workflow below and at milestone
close. A finding's correct resolution is sometimes "add a sentence saying this reference is
historical", and a blocking gate whose escape hatch is one sentence trains people to write the
sentence instead of to read the file. Supersessions are also rare (3 in the whole log), so a
per-commit scan would cost more than it returns.

**Declined — a general prose-versus-code drift linter.** Three of #4852's four contradictions are
semantic claims about how the code behaves, and no grep adjudicates those. Three reasons, in the
order that decided it:

1. **The cheap proxy was already tried here and failed in the field.** `customer-journey-map.md`
   carried a warning note that was dated, hedged, issue-linked, and explicit that the gate was intent
   rather than behaviour — everything a "mark your code-state claims" convention would ask for. It
   went stale anyway when the gate shipped, and *before* that it had already misled a reader into
   filing #3640 as an S1 funnel blocker. More hedging is not the mechanism.
2. **A check that cannot say "no" corrupts the gate it sits in.** A prose linter's false-positive
   rate is unbounded, and a noisy check in a required gate is worked around within a week.
3. **The failure is not omission, so a completeness check would not have caught it.** DEC-035's
   `Impacted Docs:` field was **filled in and complete-looking** — it named
   `practitioner-first-blueprint.md §8`, and that file *was* corrected. It simply did not name
   `product-constitution.md`, which carried the same rule. Enforcing the field's presence changes
   nothing; the author answered from the file they were holding. See DEC-102.

**A third class, found the day this section was written, that the adopted check does NOT catch.**
While #4852 was in review, a second agent swept the log for the same defect class and found eight
more. The check above would have caught two of them. The other six are not missed edits but
**partial** ones — the superseding entry's `Impacted Docs` was filled in and looked complete — and
three of those change what a person would build. Worse, one is not a supersession at all:

> `AGENTS.md` states the `ITenantOwned` hard invariant and its exceptions, and cites **DEC-003** for
> the founding one: *"`PractitionerProfile` (DEC-003)"*. `DEC-003` in the log is **"Membership freeze
> and refund coupling", Status Open**. Measured 2026-09-01: **26 files** cite DEC-003 for
> platform-scope — 18 code and test files including `TenantOwnershipCoverageTests`, plus 8 documents
> — and **six later DEC entries cite it the same way**, as settled precedent. `PractitionerProfile`
> really is `IPlatformOwned`; the code is right. **The decision recording why was never written**, and
> DEC-003 became its citation by repetition.

No supersession exists there, so nothing in the adopted check can see it. The reference is simply
*wrong*, and it was made load-bearing by being repeated — including by the paragraph whose own
subject is that undocumented exceptions corrode an invariant. Tracked as #4861; named here because
the limitation belongs next to the mechanism it limits.

**The same #4861 sweep found two more of this shape the check would also miss, for the same reason:**
DEC-012 (client portability) was superseded in substance by DEC-097, and DEC-060 (cancellation-window
Pro-gate) was overtaken by DEC-093's closed set of what Pro sells — in neither case does the newer
entry name the older one by number; the link is visible only through reading the code (DEC-097's
shipped `TeacherClientAct`, DEC-093's enumerated Pro feature list) against the older entry's claim.
The check's boundary stated above — supersession detector, not citation or contradiction validator —
covers all three, not only the DEC-003 case.

**Resolved on #4861 (2026-09-02).** `DEC-011 (only its InstructorAssignment part is DEC-031's)` — "TeacherProfile tenancy scope" — already covered this
ground under the aggregate's old name and needed only its stale `Status: Open` / hybrid `Current
Direction` corrected to match what shipped, so it became the record rather than a new entry. Every
wrong citation found (26 files: AGENTS.md, 18 code/test files, 7 other docs, plus the six later DEC
entries in the log itself that repeated the same number) was repointed to DEC-011, and DEC-003 now
carries a redirect note for anyone who lands there directly. The boundary this section draws did not
move: the fix required a human to read DEC-011 and judge that its subject matched, which is exactly
the step the adopted check still cannot automate.

**What this changes about the mechanism:** nothing, and that is the point. The check answers "does
this file know the decision it cites was replaced?" It cannot answer "does this file cite the
*right* decision?", because that needs someone to read the entry and know the subject. Extending it
toward the second question would mean guessing which DEC a file *meant*, which is the unbounded
false-positive problem this section already declined. **The honest boundary is: the check is a
supersession detector, not a citation validator** — and a citation that was never right is the class
it will never see.

**Also declined — auto-escalating doc gaps to blocking issues.** Unchanged from *Documentation
Evidence in Release Readiness* below: gaps are tracked as follow-ups. Nothing measured in #4852
suggests otherwise.

**Residual risk, stated rather than closed.** Everything except the superseded-citation shape is
still caught only by manual review. The exposure concentrates in `docs/product/**` and
`docs/architecture/domain/**` — documents that describe *intended* design and therefore say
"today" about code that moves underneath them. When writing one, prefer naming the mechanism and
its issue over asserting a state; when reading one, treat any present-tense claim about code as a
claim to verify, not a fact. That is a habit, not a gate, and it is named here so the next person
knows a gate was considered and why there is not one.

### Drift resolution workflow

1. Identify drift via `flowos audit <N>` / `flowos drift`, `pwsh ./scripts/tooling/superseded-dec-check.ps1`
   (exit 2 on findings), or manual milestone-close review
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
| No TRC-TBD trace IDs on milestone issues | Blocking | Manual milestone review (no automated release-gate command yet) |
| All milestone Feature issues have `Invariants Covered:` | Warning | `flowos audit <N>` (per-issue) |
| All milestone Feature issues have `Events Affected:` | Warning | `flowos audit <N>` (per-issue) |
| All milestone Task issues have `Command/Query Scope:` | Warning | `flowos audit <N>` (per-issue) |
| Context index rebuilt and valid | Blocking (pre-commit) | Pre-commit hook |
| Docs updated for changed architecture/behaviour | Human review | PR review checklist |

---

## Documentation Evidence in Release Readiness

Documentation readiness feeds into milestone close. There is no automated release-quality-gate
command yet (see `docs/architecture/governance-operating-model.md` → Quality Governance) — this
is manual milestone review today:

1. Run `flowos audit <N>` across milestone issues (or `flowos drift` for the backlog) to surface TRC-TBD count and missing-field counts
2. A non-zero TRC-TBD count on a milestone issue blocks a `Ready` verdict — resolve before closing the milestone
3. Documentation gaps found during review are tracked as follow-up issues, not auto-escalated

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
