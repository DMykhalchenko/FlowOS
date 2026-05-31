# FlowOS Backlog Governance Recovery Plan

**Created:** 2026-05-31
**Status:** Active
**Related:** #180 (parent epic), #181, #182, #183
**Owner decisions required:** See Open Decisions

## Purpose

Restore backlog and governance process order after introducing `FlowOS.Tools.GitHub`.
Priority: make reports reliable and the backlog usable. Do not expand automation for its own sake.

## Recovery Sequence

### Step 1 — Stabilize tool invocation and report generation (done)

- `dotnet build`: pass — 0 errors.
- `dotnet test`: pass — 102/102 (tool tests) + 14/14 (architecture tests).
- `flowos-github backlog normalize`: working — 50 errors, 61 warnings, 0 false-positive relations.
- Three optional config stubs created: `label-taxonomy.flowos.json`, `milestones.flowos.json`, `project-fields.flowos.json`.
- GraphQL `closingIssuesReferences` and `ProjectV2FieldConfiguration` bugs fixed in #184 (2026-05-31). All false-positive "58 safe-to-apply relations" resolved — all body mirrors already existed. `Export-BacklogState.ps1` deleted.

### Step 2 — Establish canonical taxonomy and backlog normalization policy (#181)

- Document canonical label taxonomy, milestone roadmap, project assignment, and relation strategy.
- Define blocking vs. advisory workflow policy.
- Define safe apply policy.
- **Must complete before any broad label or relation mutation.**

### Step 3 — Audit and consolidate governance backlog (#182)

- Classify issues #109, #112–#118, #121–#122, #128–#144.
- Add dependency notes, report-first notes; remove mutation-first wording.
- Prefer comments over body rewrites.

### Step 4 — Classify workflows (#183)

- Inventory `.github/workflows/**`.
- Produce workflow policy audit (see `github-workflow-policy-audit.md`).

### Step 5 — Apply non-destructive backlog normalization (requires owner review)

- **Body mirrors**: All 58 issues confirmed present — no relation repairs needed. `relation repair` shows 58 AlreadyPresent.
- **Priority label additions**: 16 issues with legacy labels need canonical additions (see Phase 4 normalization plan).
  - `priority:high` → add `priority:P1`: #153–#159, #165–#168, #171
  - `priority:medium` → add `priority:P2`: #163, #164, #169, #170
- **Label color/description normalization**: 50 drift errors are label color mismatches from taxonomy config. Requires policy decision before applying `label sync`.
- **Native sub-issue hierarchy**: 24 drift warnings indicate GitHub native sub-issue links may be missing; body mirrors exist.
- Do not delete legacy labels.
- Do not auto-apply Project v2 mutations.

### Step 6 — Extend FlowOS.Tools.GitHub only for concrete gaps

- See Tool Gaps section.
- No new commands in this pass unless a concrete gap is confirmed.

### Step 7 — Defer portfolio/AI/delivery automation

- #114, #115, #116, #118, #132, #138, #143, #144 remain deferred.
- No studio-product domain behavior in this pass.

## Constraints

- No automatic destructive mutations (no label deletion, no issue deletion, no Project v2 field overwrite).
- Scheduled workflows must be report-only.
- Mutations require `--apply --confirm` and human review.
- `FlowOS.Tools.GitHub` is the canonical interface; `gh` CLI for simple one-off operations only.
- No raw GraphQL.

## Current State (2026-05-31)

| Check | Result |
|-------|--------|
| `dotnet build` | Pass — 0 errors, 0 warnings |
| `dotnet test` | Pass — 14/14 |
| `flowos-github backlog normalize` | 50 errors, 35 warnings, 58 safe-to-apply relations |
| GraphQL warnings | `closingIssuesReferences` absent on `Issue` type; `ProjectV2FieldConfiguration` union selection errors |
| Optional config files | Created as stubs (see Step 1) |
| Label taxonomy | Mixed: `priority:P1` (canonical) coexists with `priority:high`, `priority: high` (legacy) |

## Open Decisions

| ID | Question | Owner |
|----|----------|-------|
| OD-1 | Apply 58 safe body-mirror relations now or defer to Step 5? | Owner |
| OD-2 | Priority for Telegram/UI issues (#153–#164): P1 or P2? | Owner |
| OD-3 | Fix GraphQL `closingIssuesReferences` query in tool (reduces WARN noise)? | Owner |
| OD-4 | Issue process guard: should `### Project` section be required for governance/epic issue types? Currently triggers `status:needs-info` on #180–#183. | Owner |
| OD-5 | Create `WORKFLOW_DISPATCH ONLY` workflow for relation repair apply / label sync / milestone normalize apply? | Owner |

## Tool Gaps Identified

| Gap | Status | Priority |
| --- | ------ | -------- |
| GraphQL `closingIssuesReferences` on `Issue` type | **RESOLVED** — fixed in #184 (2026-05-31) | Done |
| `ProjectV2FieldConfiguration` union selection | **RESOLVED** — fixed in #184 (2026-05-31) | Done |
| Label taxonomy drift detection | **RESOLVED** — `label-taxonomy.flowos.json` created; drift now detects label color/description mismatches | Done |
| Project assignment apply | Open — no `flowos-github project assign` command | Low/Defer |
| Workflow audit report command | Open — no `flowos-github workflow audit`; manual classification | Low/Defer |

## References

- `docs/process/project-management/github-management-automation.md`
- `docs/process/project-management/github-workflow-policy-audit.md`
- `scripts/github/backlog-map.flowos.json`
- `scripts/github/label-taxonomy.flowos.json`
- `scripts/github/milestones.flowos.json`
- `scripts/github/project-fields.flowos.json`
- `.tmp/flowos/backlog-normalization/backlog-normalize-summary.md`
