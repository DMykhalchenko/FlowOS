# AI-Assisted Backlog Refinement

Trace ID: TRC-PROC-AI-BACKLOG-001
Related: TRC-TBD-GOVERNANCE (issue #138), `docs/process/project-management/issue-traceability-rules.md`

---

## Purpose

Define the workflow, governance constraints, traceability preservation rules, and human review checkpoints for AI-assisted backlog refinement in the FlowOS repository.

AI assistance accelerates refinement but does not replace human judgment on scope, priority, or architectural decisions. All AI-generated output is advisory until a human approves.

---

## Refinement Workflow

```
Backlog Issue (status: Needs Refinement)
         │
         ▼
1. AI reads issue body, labels, parent relation, and linked docs.
         │
         ▼
2. AI emits a refinement recommendation (see §Recommendation Format).
         │
         ▼
3. Human review checkpoint A — owner inspects recommendation.
   ├── Accept → owner applies normalisation: updates body, labels, fields.
   ├── Revise → owner amends the recommendation and applies it.
   └── Reject → owner notes reason; issue stays in Needs Refinement.
         │
         ▼
4. `flowos normalize --dry-run` — preview mutations. *(Currently backlog-wide, not per-issue — see note at the end of this section.)*
         │
         ▼
5. Human review checkpoint B — owner inspects dry-run diff.
   └── Approve → owner runs `flowos normalize` without `--dry-run`.
         │
         ▼
6. Issue moves to status: Ready.
```

### Triggering Conditions

AI refinement assistance is appropriate when an issue meets **all** of the following:

- `status:needs-refinement` label is present, or the Readiness field is `Needs Refinement`.
- The issue type is Epic, Feature, Task, or Bug (not Chore or Documentation unless explicitly requested).
- The parent relation exists for Feature/Task/Bug, or the absence is the item being refined.

### Out of Scope

AI refinement assistance must **not**:

- Change the issue `type:*` label without explicit owner confirmation.
- Assign or change a milestone without explicit owner confirmation.
- Approve its own output — the AI may draft; a human must approve (checkpoint A).
- Auto-apply mutations — a human must explicitly run the apply step.

> **Tool-name note (flowos-ops migration):** this workflow predates the current `flowos` CLI and described a per-issue `--dry-run`/`--confirm`-gated normalize with its own audit trail. The current `flowos normalize` command normalizes legacy body metadata across the whole backlog in one pass (`--dry-run` to preview, no flag to apply) — there is no current per-issue-scoped equivalent with a separate confirm gate. The checkpoint/approval discipline in this doc still applies; re-scoping the tooling itself to per-issue is a content decision outside this pass.

---

## Recommendation Format

AI-generated refinement output must follow this structure to be actionable and reviewable:

```markdown
## AI Refinement Recommendation — Issue #N

**Proposed title:** <revised title if needed, else UNCHANGED>

**Proposed labels:**
- type: <label> (current: <current>)
- priority: <label> (current: <current>)
- domain: <label> (current: <current>)

**Proposed Trace IDs:** <real IDs or explicit placeholder rationale>

**Missing required fields:**
- <field>: <proposed value>

**Acceptance criteria (proposed):**
- [ ] ...

**Test expectations (proposed):**
- ...

**Open questions (human must resolve):**
1. ...

**Rationale:** <why these changes are recommended, what gaps they close>
```

Output that omits the **Open questions** and **Rationale** sections is incomplete and must not be applied.

---

## Governance Constraints

1. **Human approval is mandatory.** No AI-generated refinement may be applied without a human completing checkpoint A (§Refinement Workflow). Running `flowos normalize` without `--dry-run` is the technical gate (see the tool-name note above — currently backlog-wide, not per-issue).

2. **Source-of-truth hierarchy is not negotiable.** AI recommendations must not contradict `AGENTS.md`, `.github/ISSUE_TEMPLATE/*.yml`, or the label taxonomy in `tools/FlowOS.Tools.GitHub/Defaults/*.cs`. If a conflict exists, raise it as an open question — do not silently override.

3. **No invented scope.** AI must not add acceptance criteria or test expectations that describe behavior not stated in or clearly implied by the existing issue, linked parent, or domain docs. If scope is ambiguous, it goes into Open questions.

4. **Placeholder Trace IDs (`TRC-TBD-*`) are intake only.** AI must propose a real Trace ID using the narrowest matching family from `docs/process/project-management/issue-traceability-rules.md §Trace ID Strategy`. If no suitable real ID exists yet, the AI must say so explicitly and not promote the placeholder as final.

5. **Mutation audit trail.** All auto-applied CLI mutations are logged to `.flowos-tooling/audit.json` (per AGENTS.md → Mutation safety rules). AI-assisted refinement sessions must result in at least one audit entry before the issue can be considered refined.

6. **Constitution-governed fields are off limits.** Fields that touch `docs/product/product-constitution.md`, `AGENTS.md`, or `.github/CODEOWNERS` must not be changed through backlog refinement tooling. Raise a constitutional amendment PR if the change is genuinely needed.

---

## Traceability Preservation Rules

These rules ensure that AI-assisted refinement does not silently break the trace graph defined in `docs/process/project-management/issue-traceability-rules.md`.

### Before applying a recommendation

1. Verify the issue's current Trace IDs exist in the owning source-of-truth document (domain trace matrix or the owning process/architecture doc).
2. If the AI proposes replacing a placeholder with a real ID, confirm the real ID is declared in its owning document — or create that declaration in the same change.
3. If the AI proposes adding invariant, event, or command/query references, verify those identifiers exist in `docs/domain/invariants.md`, `docs/domain/events.md`, or `docs/domain/commands-and-queries.md` respectively.

### During normalization

4. Do not remove existing Trace IDs unless the owning document has been updated to mark the row superseded.
5. If parent relation changes, run `flowos drift` afterward to confirm the graph remains consistent (dedicated per-issue relation-repair isn't in the current CLI — `drift` is the closest governance-wide check).
6. A refinement that introduces a new domain command, query, or event must be accompanied by (or block on) a documentation update to the owning domain doc — it cannot be deferred to a later PR silently.

### Placeholder resolution

7. A `TRC-TBD-*` placeholder may remain on an issue only in `Backlog` or `Needs Refinement` status.
8. An issue cannot transition to `Ready` while carrying only a `TRC-TBD-*` placeholder unless the owner explicitly records `Manual Verification Required` with a rationale.
9. AI must flag every unresolved placeholder in its recommendation and propose a replacement or ask for owner input.

---

## Human Review Checkpoints

### Checkpoint A — Recommendation Review

**Trigger:** AI produces a refinement recommendation.

**Who:** Issue owner or designated reviewer (see `CODEOWNERS` for domain-critical issues).

**What to verify:**

| Check | Pass condition |
|-------|---------------|
| Scope accuracy | No invented behavior; all ACs are in scope |
| Trace ID validity | Real IDs declared in owning docs, or placeholder with explicit rationale |
| Label correctness | `type:*`, `priority:*`, `domain:*` all correct per taxonomy |
| Parent relation | Present and correct for Feature/Task/Bug |
| Open questions | All AI-flagged ambiguities are resolved or explicitly deferred |
| Constitutional fields | None modified |

**Outcome:**
- Accept (with or without amendments) → proceed to step 4.
- Reject → add a comment with reason; do not proceed.

### Checkpoint B — Dry-Run Diff Review

**Trigger:** `flowos normalize --dry-run` output is ready (currently backlog-wide — see the tool-name note above).

**Who:** Same as Checkpoint A.

**What to verify:**

| Check | Pass condition |
|-------|---------------|
| Mutations are expected | Every proposed change was in the accepted recommendation |
| No `ManualOnly` findings | Or owner explicitly accepts each `ManualOnly` item |
| Audit log will capture the run | Running without `--dry-run` triggers the audit write |

**Outcome:**
- Approve → run `flowos normalize` (without `--dry-run`).
- Request changes → revise recommendation and repeat from step 2.

### Checkpoint C — Post-Normalization Verification (optional, recommended for P1/P2)

**Trigger:** Normalization applied; issue transitions to `Ready`.

**Who:** Issue owner.

**What to verify:**

- Issue body satisfies the relevant `.github/ISSUE_TEMPLATE/*.yml` required fields.
- Trace IDs are real and declared in their owning documents.
- `flowos audit <N>` reports no hard blockers.

---

## Related Documents

- `docs/process/project-management/issue-traceability-rules.md` — Trace ID families, graph model, coverage rules
- `docs/process/project-management/label-taxonomy.md` — label taxonomy policy
- `docs/process/constitution-governance.md` — amendment rules for constitution-owned fields
- `docs/process/ai-assisted-engineering/context-index-ai-usage.md` — context loading guide for AI agents
- `AGENTS.md` — canonical operating rules; overrides all other guidance on conflict
