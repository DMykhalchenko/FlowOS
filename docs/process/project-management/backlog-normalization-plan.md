# Backlog Normalization Plan

**Date:** 2026-06-01 (updated)
**Related:** #180, #181, #182, #174, #191, #192
**Status:** Phase 2A Project field apply complete. Work Type, Priority, Domain, Size populated for all inferable issues. Remaining 142 missing values are explicitly deferred fields.
**Commands run:** `flowos-github state export`, `flowos-github drift detect`, `flowos-github drift plan`, `flowos-github backlog normalize`, `flowos-github relation repair`, `flowos-github label sync`, `flowos-github project fields detect`, `flowos-github project fields plan`, `flowos-github project fields apply --confirm`

---

## Current Drift State (2026-06-01 — final label cleanup pass)

| Metric | Baseline | After OD-2 | After label sync | After PR #188 | Final |
| ------ | -------- | ---------- | ---------------- | ------------- | ----- |
| Drift errors (sev=2) | 50 | 50 | 7 | **0** | **0** |
| Drift warnings (sev=1) | 61 | 30 | 50 | 2 | **2** |
| Drift info (sev=0) | — | — | — | 50 | **50** |
| Plan SafeToApply (relation) | 58 | 58 | 52 | **0** | **0** |
| Relation safe-to-apply | 0 | 0 | 0 | 0 | 0 |
| Relation already-present | 58 | 58 | 58 | 58 | 58 |

**Legacy label deletion (2026-06-01):** All 6 targeted legacy labels (`priority:high`, `priority:medium`, `type: feature`, `type: task`, `type: bug`, `type: epic`) were verified at 0 usage across all issues. All were already absent from the repository — they were removed in an earlier pass. The 5 mixed taxonomy errors have been fully resolved.

**Remaining 2 warnings:** #174 and #175 not assigned to the FlowOS Roadmap project.

**50 Info findings:** `ParentRelationCoveredByBodyMirror` — body-mirror relations are present for all 58 backlog-map pairs but native GitHub sub-issue links are absent. These are informational; body mirrors serve as the accepted fallback. Deferred to a future native-relation pass.

---

## Error Breakdown

### Category A — Label color mismatch (25 errors)

The `label-taxonomy.flowos.json` file defines target colors that differ from current GitHub label colors.
These are not accidental drift — they represent the desired canonical standard.

**Affected labels:**
`type:chore`, `priority:P0`–`P3`, `severity:S2`–`S4`, `status:blocked`,
`domain:crm`, `domain:memberships`, `domain:payments`, `domain:gamification`, `domain:shop`,
`domain:analytics`, `domain:ui`, `domain:integrations`, `security`, `gdpr`,
`tech-debt`, `needs-decision`, `size:XS`, `size:XL`

**Classification:** Needs Policy Decision

Apply with: `flowos-github label sync --dry-run` (preview), then `flowos-github label sync` after owner approval.

---

### Category B — Mixed label taxonomy (5 errors)

Both canonical and legacy label formats coexist on the repository:

| Canonical | Legacy (present) |
| --------- | ---------------- |
| `type:feature` | `type: feature` (space) |
| `type:task` | `type: task` (space) |
| `type:bug` | `type: bug` (space) |
| `type:epic` | `type: epic` (space) |
| `priority:P*` | `priority:high`, `priority:medium`, `priority: high` etc. |

**Classification:** Needs Policy Decision (migration direction is clear; timing and whether to rename/delete legacy labels requires approval)

---

### Category C — Missing canonical priority label (16 errors)

Issues with legacy priority labels that do not have canonical `priority:P*` labels.
The canonical label should be added alongside (not replacing) the legacy one.

**Proposed safe additions:**

```sh
# priority:high → priority:P1
gh issue edit 153 --add-label priority:P1 --repo DMykhalchenko/FlowOS
gh issue edit 154 --add-label priority:P1 --repo DMykhalchenko/FlowOS
gh issue edit 155 --add-label priority:P1 --repo DMykhalchenko/FlowOS
gh issue edit 156 --add-label priority:P1 --repo DMykhalchenko/FlowOS
gh issue edit 157 --add-label priority:P1 --repo DMykhalchenko/FlowOS
gh issue edit 158 --add-label priority:P1 --repo DMykhalchenko/FlowOS
gh issue edit 159 --add-label priority:P1 --repo DMykhalchenko/FlowOS
gh issue edit 165 --add-label priority:P1 --repo DMykhalchenko/FlowOS
gh issue edit 166 --add-label priority:P1 --repo DMykhalchenko/FlowOS
gh issue edit 167 --add-label priority:P1 --repo DMykhalchenko/FlowOS
gh issue edit 168 --add-label priority:P1 --repo DMykhalchenko/FlowOS
gh issue edit 171 --add-label priority:P1 --repo DMykhalchenko/FlowOS

# priority:medium → priority:P2
gh issue edit 163 --add-label priority:P2 --repo DMykhalchenko/FlowOS
gh issue edit 164 --add-label priority:P2 --repo DMykhalchenko/FlowOS
gh issue edit 169 --add-label priority:P2 --repo DMykhalchenko/FlowOS
gh issue edit 170 --add-label priority:P2 --repo DMykhalchenko/FlowOS
```

**Classification:** Safe Changes — awaiting owner confirmation (OD-2)

---

### Category D — Missing Project assignment (4 errors)

Issues not assigned to the FlowOS Roadmap project:

| Issue | Title |
| ----- | ----- |
| #171 | `[Task] Populate integration architecture documentation baseline` |
| #174 | `[Task] Add safe GitHub settings and Project management commands` |
| #175 | `[Task] Add scheduled governance audit automation` |
| + others from Telegram/Integrations group | (see full drift JSON) |

**Classification:** Needs Tool Fix — no `flowos-github project assign` command exists; requires manual Project v2 assignment in GitHub UI or a future CLI command.

---

## Warning Breakdown

### Category W-A — Label description mismatch (37 warnings)

Labels exist on GitHub with empty or different descriptions from the taxonomy.
The taxonomy defines the desired descriptions.

**Classification:** Needs Policy Decision — apply with `flowos-github label sync` after color policy is decided. Descriptions are low-risk but should be batch-applied alongside color changes.

---

### Category W-B — Native sub-issue hierarchy (24 warnings)

The drift checker reports that issues should be children of their backlog-map parents according to GitHub's native sub-issue relation API, but native relations may not exist. Body-mirror relations are confirmed present for all 58 pairs.

Example warnings:

- Issue #38 should be a child of #37 (M0 Quality Gates group)
- Issue #109 should be a child of #119 (Governance group)
- etc.

**Classification:** Needs Tool Fix / Needs Policy Decision

Native sub-issue links require either:

1. GitHub UI (manual, issue-by-issue)
2. A future `flowos-github relation apply --native` command using the GitHub sub-issues mutation API

Body mirrors are the current fallback and are already in place.

---

## Classification Summary (updated 2026-06-01)

| Category | Count | Status | Requires |
| -------- | ----- | ------ | -------- |
| A — Label color mismatch | 25 errors | **Resolved** (PR #185) | — |
| B — Mixed taxonomy (repo-level) | 5 errors | Partially addressed — see note | Repository label deletion (deferred) |
| C — Missing canonical priority | 16 errors | **Resolved** (OD-2) | — |
| D — Missing Project assignment | 2 errors | Open (#174, #175) | Future `project assign` command or UI |
| W-A — Label description mismatch | 37 warnings | **Resolved** (PR #185) | — |
| W-B — Native sub-issue hierarchy | 50 warnings | Open / Deferred | Body mirrors already present |

**Note on Category B:** The 5 mixed taxonomy errors are repository-level — the drift checker detects that both canonical labels (`type:feature`) and legacy labels (`type: feature`) exist in the repository label list, regardless of issue usage. The issue-level cleanup (PR #186) removed `priority:high` / `priority:medium` from 16 issues where canonical equivalents were present. However, the legacy labels still exist in the repository. These 5 errors will remain until the legacy labels are deleted from the repository. No issue carries dual priority labels any longer; the `type: *` legacy labels are on no open issues.

---

## Next Steps (post PR #186)

### 1 — Mixed taxonomy (5 errors) — repository label deletion (deferred)

Issue-level cleanup is complete. The 5 remaining errors require deleting legacy repository labels:

- `type: feature`, `type: task`, `type: bug`, `type: epic` (with space)
- `priority:high`, `priority:medium` (human-readable priority labels)

These are safe to delete only after confirming no issue (open or closed) carries them. Since `type: *` labels with spaces returned zero results even with `--state all`, they are safe to delete. `priority:high` and `priority:medium` have been removed from all issues in this pass.

Deferred to a dedicated cleanup PR. No automation needed — `gh label delete` is sufficient.

**Risk:** Deleting repository labels is irreversible. Must confirm zero usage first.

### Superseded: per-issue label removal (completed in PR #186)

Recommended issue: `[Task] Remove legacy labels from issues after canonical taxonomy sync`

Scope:

- remove legacy labels only where the canonical equivalent already exists on the same issue;
- dry-run first;
- no label deletion from repository;
- no Project mutation;
- no relation mutation.

Potential command shape (if repeated cleanup is expected in future):

- `gh issue edit --remove-label` for one-off cleanup;
- `flowos-github label normalize-issues --dry-run` only if this pattern recurs across milestones.

### 2 — Project assignment (2 errors, deferred)

Two issues are not assigned to the FlowOS Roadmap project. Requires `flowos-github project assign` (not yet implemented) or manual GitHub UI assignment. Defer until the command exists or the next Project field cleanup pass.

### 3 — Native sub-issue hierarchy (50 warnings, deferred)

Body-mirror parent relations are confirmed present for all 58 pairs. Native GitHub sub-issue links (the first-class `Sub-issues` relation) may be absent. Creating native sub-issue links requires either:

- GitHub UI (manual)
- A future `flowos-github relation apply --native` command

Deferred. The 50 warnings are structural/advisory — they do not block delivery. Body mirrors serve as the fallback until native relations are managed.

### 4 — Project field synchronization (new finding, deferred to #174)

**Observation (2026-06-01):** GitHub Project items are assigned (issues appear in FlowOS Roadmap) but all Project fields are empty for most items. Empty fields observed:

- Team, Iteration, Quarter
- Priority, Size, Domain
- Target Milestone, Risk
- Work Type, Trace IDs
- Readiness, Owner Role

**Policy (source of truth is local):**

Project fields are operational projections, not the source of truth. The canonical data lives in:

- `priority:*` labels → Priority field
- `size:*` labels → Size field
- `domain:*` labels → Domain field
- `milestone.title` → Target Milestone field
- Issue body `Trace IDs:` section → Trace IDs field

Project field sync must be report-first: detect drift, plan changes, apply only with explicit confirmation. No scheduled mutation. Field sync is never automatic.

**Tool gap:** `FlowOS.Tools.GitHub` has no project field detection or sync commands. The existing `flowos-github project sync` command exists but does not cover individual field values. Required commands:

| Command | Description |
| ------- | ----------- |
| `flowos-github project fields detect` | Read current Project field values and compare against issue metadata; generate drift report |
| `flowos-github project fields plan` | Classify each detected drift as SafeToApply, RequiresConfirmation, or ManualOnly |
| `flowos-github project fields apply --confirm` | Apply SafeToApply changes from a plan; requires explicit flag |

Supported field types required: SingleSelect, Text. No iteration or date fields in this pass.

**Implementation deferred to #174.** Do not implement in the current normalization pass.

---

## Project Fields as Operational Metadata

**Updated principle (2026-06-01):**

Reports are diagnostic outputs, not the source of truth. The primary goal is structured metadata — not body regex validation and not report perfection.

### Current problem

Issues have become overloaded with large, regex-validated body sections to carry structured metadata (priority, size, domain, trace IDs, readiness). At the same time, GitHub Project fields for all of these dimensions are empty. This is backwards.

### Correct model

| Layer | Role |
| ----- | ---- |
| Local docs/config | Source of truth for rules and policy |
| Labels, milestone | Canonical tagging and release assignment |
| GitHub Project fields | Operational structured metadata projection |
| Issue body | Context, acceptance criteria, domain notes, risks, implementation guidance |
| Body `Parent relation:` | Fallback body mirror — temporary until native relations are managed |
| Reports | Diagnostic — explain drift, not authoritative |

Issue body should NOT duplicate all structured metadata when Project fields exist. Body regex validation should become a fallback, not the primary structured metadata mechanism.

### Canonical field mapping

| Local source | Project field | Example |
| ------------ | ------------- | ------- |
| `priority:P1` label | Priority | P1 |
| `size:M` label | Size | M |
| `domain:platform` label | Domain | Platform |
| `type:feature` label | Work Type | Feature |
| Milestone `M0 - Foundation & Pre-MVP Setup` | Target Milestone | M0 |
| Issue body `Trace IDs:` section | Trace IDs | TRC-... |
| `risk:*` label or body Risk section | Risk | Medium |
| Status label or Readiness body section | Readiness | Ready |
| Assignee / team config | Owner Role / Team | Delivery Owner |

### Transition policy

**Phase 1 — Current (detect, report-only):**

- Continue using labels and body as the fallback source.
- Detect missing Project fields via `flowos-github project fields detect`.
- Report field gaps as drift findings.
- Do not apply any field values automatically.

**Phase 2 — Apply field values (requires #174, explicit confirmation):**

- Apply Project field values from labels/milestone/body using `flowos-github project fields apply --confirm`.
- Canonical mapping table (above) defines the apply logic.
- No scheduled mutation. Apply only after human review of the plan.

**Phase 3 — Simplify issue templates and guards (deferred, requires Wave 2 workflows to be stable):**

- Reduce required body sections as Project fields take over structured metadata.
- Guards should validate Project fields OR fallback body metadata, not require both.
- Blocking checks limited to truly required minimums.
- Report-only workflows can explain missing fields without blocking.

### Guard simplification (conceptual, deferred to Wave 2/3)

The current `issue-process-guard.yml` and `issue-process-feedback.yml` validate body sections that duplicate Project field intent (e.g., `Trace IDs:` in body, `Command/Query Scope:` in body). Over time:

- Body regex checks should be reduced.
- Structured metadata should live in Project fields.
- Guards should validate Project fields where available and fall back to body parsing only when fields are absent.

Do not change workflows in this pass. This is a design note for Wave 2 planning.

---

## #174 Phase 1 — Project Field Detect/Report (implementation plan, not yet implemented)

### Goal

Detect empty or mismatched GitHub Project field values by comparing against issue metadata (labels, milestone, body). Generate a report classifying each gap. No mutations.

### Scope

- Read all Project items for the configured project (`FlowOS Roadmap`).
- For each item, read the current field values.
- Infer the expected field values from:
  - `priority:P*` label → Priority field
  - `size:*` label → Size field
  - `domain:*` label → Domain field
  - `type:*` label → Work Type field
  - Issue milestone title → Target Milestone field
  - Issue body `Trace IDs:` section → Trace IDs text field
- Compare expected vs actual for each field.
- Emit `ProjectFieldMissing` (field is empty, expected value can be inferred) or `ProjectFieldMismatch` (field set but differs from inferred value).
- Write markdown + JSON report.
- Exit 0 on success; exit 1 on tool failure; exit 2 only if `--strict`.

### Command shape

```sh
# Detect: read Project field values and compare against issue metadata
flowos-github project fields detect \
  [--owner DMykhalchenko] [--repo FlowOS] \
  [--project "FlowOS Roadmap"] \
  [--out .tmp/flowos/project-fields]

# Plan: classify each finding
flowos-github project fields plan \
  [--drift .tmp/flowos/project-fields/project-fields-drift.json] \
  [--out .tmp/flowos/project-fields/project-fields-plan.md]
```

### Required field type support

- `SingleSelect` — Priority, Size, Domain, Work Type, Risk, Readiness, Team, Owner Role
- `Text` — Trace IDs, Target Milestone (if stored as text)

### Out of scope for Phase 1

- Iteration fields (date-based, not label-derivable)
- Date fields
- Number fields
- Any mutation (Phase 2 only)
- Scheduled workflow (Phase 2 only)

### Local config dependency

`scripts/github/project-fields.flowos.json` already defines the field definitions. Phase 1 uses this file to know which fields exist and what values are valid for each SingleSelect field.

### GraphQL dependencies

Fetching Project item field values requires:

- `node(id: $projectId) { ... on ProjectV2 { items { ... { fieldValues { ... } } } } }` — or paginate over `items` with field value subselection.
- Existing `ProjectItemDetails` query already fetches field values for a single item. Phase 1 will need a paginated version for all project items.

### Data flow

```text
state export (labels, milestone, body)
  ↓
project fields detect (read Project item fieldValues)
  ↓
compare: inferred expected vs actual per field
  ↓
project-fields-drift.json + .md report
  ↓
project fields plan (classify: SafeToApply / RequiresConfirmation / ManualOnly)
  ↓
project-fields-plan.md
```

### Not implemented in this pass — implement when explicitly scoped

---

## Phase 2A Project Field Apply — Complete (2026-06-01)

**Reference:** #192 (implementation), #191 (baseline review)

### Applied fields

These fields are now populated for all issues where a value can be inferred from labels:

| Field | Source | Issues Updated |
|---|---|---|
| Work Type | `type:*` label | ~79 |
| Priority | `priority:P*` label | ~85 |
| Domain | `domain:*` label | ~76 |
| Size | `size:*` label | ~43 |

**Total applied: 286** across all Phase 2A fields.

### Deferred fields (ManualOnly — 142 remaining missing)

These fields remain empty and must not be populated automatically:

| Field | Reason |
|---|---|
| Target Milestone | Text vs SingleSelect format decision pending |
| Trace IDs | TRC-TBD-* placeholders require resolution; real IDs deferred pending explicit approval |
| Readiness | Inference rule not defined |
| Risk | Inference rule not defined |
| Owner Role | Requires human assignment confirmation |
| Team | Inference rule not defined |
| Iteration | Sprint assignment must not be automated |
| Quarter | Derives from roadmap decisions, not labels |

### Project schema alignment rule

GitHub Project SingleSelect fields must contain options that match the values in `scripts/github/project-fields.flowos.json`. Option lookup is case-insensitive, but a missing option blocks apply with an `Unresolvable` status.

**Domain field options added in this pass** (were missing from the live project):
- Architecture
- Documentation
- Quality
- Security

These were added via the `updateProjectV2Field` mutation while preserving existing option IDs.

### Operating model

1. Executor receives issue number.
2. Project fields are the primary planning metadata (Work Type, Priority, Domain, Size, Target Milestone, Trace IDs, etc.).
3. Issue body is context and acceptance criteria only — not a planning metadata source.
4. An empty Project field when a label fallback exists is drift, not an acceptable state.
5. Planning tooling must query Project fields first; body parsing is only used during detect/plan to identify drift.

### Post-apply state (2026-06-01)

```
flowos-github project fields detect  →  142 missing, 0 mismatch, 0 unsupported
flowos-github project fields plan    →  0 safe, 0 confirm, 142 manual
```

All 142 remaining missing values are explicitly deferred fields. Phase 2A fields (Work Type, Priority, Domain, Size) show 0 remaining drift.

### Next step

Phase 2B scope (when explicitly opened):
- Decide Target Milestone field type (Text mirror vs SingleSelect M0–M4)
- Resolve TRC-TBD-* placeholder Trace IDs
- Define inference rules for Readiness, Risk, Owner Role, Team

---

## No Automatic Mutations

Project field values for Phase 2A were applied with explicit `--confirm` after dry-run validation.
All future mutations require the same explicit confirmation sequence:
1. `flowos-github project fields detect`
2. `flowos-github project fields plan`
3. `flowos-github project fields apply --plan ... --out ...` (dry-run)
4. Review output; resolve any schema gaps
5. `flowos-github project fields apply --plan ... --confirm --out ...`
