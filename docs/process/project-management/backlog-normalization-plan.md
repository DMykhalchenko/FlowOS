# Backlog Normalization Plan

**Date:** 2026-05-31
**Related:** #180, #181, #182
**Status:** Label sync applied (PR #185). Remaining: mixed taxonomy, Project assignment, sub-issue hierarchy.
**Commands run:** `flowos-github state export`, `flowos-github drift detect`, `flowos-github drift plan`, `flowos-github backlog normalize`, `flowos-github relation repair`, `flowos-github label sync`

---

## Current Drift State (2026-05-31 — post label sync)

| Metric | Baseline | After OD-2 | After label sync |
| ------ | -------- | ---------- | ---------------- |
| Drift errors | 50 | 50 | **7** |
| Drift warnings | 61 | 30 | **50** |
| Relation safe-to-apply | 0 | 0 | 0 |
| Relation already-present | 58 | 58 | 58 |

Label sync resolved all 25 color-mismatch errors and all 37 description-mismatch warnings.
Remaining 7 errors: 5 mixed taxonomy coexistence + 2 missing Project assignment.
Remaining 50 warnings: all native sub-issue hierarchy gaps — body mirrors confirmed present for all 58 pairs.
All label sync verified idempotent: post-sync dry-run shows "Nothing to do."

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

## Classification Summary

| Category | Count | Classification | Requires |
| -------- | ----- | -------------- | -------- |
| A — Label color mismatch | 25 errors | Needs Policy Decision | Owner approval + `label sync` |
| B — Mixed taxonomy | 5 errors | Needs Policy Decision | Owner approval + label migration plan |
| C — Missing canonical priority | 16 errors | Safe Changes | Owner confirmation (OD-2) |
| D — Missing Project assignment | 4+ errors | Needs Tool Fix | Future `project assign` command or UI |
| W-A — Label description mismatch | 37 warnings | Needs Policy Decision | Part of label sync pass |
| W-B — Native sub-issue hierarchy | 24 warnings | Needs Policy Decision | GitHub UI or future CLI command |

---

## Recommended Apply Sequence

1. **OD-2 confirmed** → Apply Category C (16 priority label additions via `gh issue edit`)
2. **Owner approves label color/description policy** → Run `flowos-github label sync --dry-run`, review, then apply
3. **Mixed taxonomy cleanup** → After label sync pass, remove legacy labels from specific issues (not delete the labels globally)
4. **Native sub-issue hierarchy** → Defer to a future pass with GitHub UI or a new CLI command
5. **Project assignment** → Defer until `flowos-github project assign` exists

---

## No Automatic Mutations

This document is a planning input. Nothing is applied automatically.
All changes require explicit owner review and confirmation before execution.
