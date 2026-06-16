# Project-Field-First Planning Policy

**Date:** 2026-06-01
**Related:** #194, #183, #174, #192, #180, #181
**Status:** Initial draft — pending owner review

---

## Purpose

This document establishes how planning metadata is partitioned between GitHub Project fields and issue body sections after Phase 2A Project field population is complete. It defines:

- which guard/template checks duplicate Project fields and should be reduced;
- which body sections remain required because they carry human context;
- the Project-field-first execution intake rule;
- recommendations for the next workflow implementation PR.

---

## Context

Phase 2A (PR #192) populated Work Type, Priority, Domain, and Size Project fields for all issues where a label-derived value could be inferred. Labels remain the canonical source; Project fields are the operational projection. Issue templates and guard workflows predate Project field adoption and still require body sections that duplicate Project field intent.

---

## 1. Guard and Template Check Inventory

### 1.1 `issue-process-guard.yml` — blocking checks

| Check | Purpose | Duplicates Project field? | Recommended action | Rationale |
|-------|---------|--------------------------|-------------------|-----------|
| `type:*` label present | Classify work type | No — label is the source for Work Type field | **Keep blocking** | Labels are the canonical source that drives Project field population. Removing this check removes the source-of-truth signal. |
| `priority:*` label present | Set planning priority | No — label is the source for Priority field | **Keep blocking** | Same as above — label is canonical; field is a projection. |
| Milestone set or `no-milestone` in body | Release assignment | No — GitHub milestone is separate from Project Target Milestone field | **Keep blocking** (milestone); **move to report-only** (body text check) | Milestone is a first-class GitHub concept. The body `no-milestone` text scan is a workaround; milestone state can be read directly from `issue.milestone`. Guard should check `issue.milestone != null` or label, not body text. |
| `### Project` section in body | Confirm Project assignment | **Yes** — duplicates Project field membership; the `project` template field renders this section | **Move to report-only → remove after field adoption** | Phase 2A applied Project field assignments. The body `### Project` section was a pre-field-era workaround. The guard checking for this heading confirms template compliance, not actual Project assignment. A real check would query the Project API. Reduce to report-only now; remove when Project field membership is verifiable in guard. |
| Epic: `Trace Scope:` in body | Traceability — epic scope | No — Trace IDs field covers individual IDs, not scope narrative | **Keep blocking** | Scope narrative is human-authored context; no Project field equivalent exists. |
| Epic: `Coverage Goal:` in body | Business coverage context | No — no Project field for this | **Keep blocking** | Human context required; not a planning metadata field. |
| Feature: `Parent relation` in body | Hierarchy fallback | No — Project field does not carry parent hierarchy | **Report-only** | Native GitHub sub-issue links are now the canonical hierarchy and are created by `relation ensure`/`repair` (NativePreferred, #1199). The body mirror is a human-readable convenience only. |
| Feature: `Trace IDs:` in body | Domain traceability | Partial — Trace IDs Project field exists but has TRC-TBD placeholders | **Keep blocking** (body check); review after TRC-TBD resolution | Body Trace IDs are currently the only non-placeholder source. Once Project field Trace IDs are populated and validated, body check can move to report-only. |
| Feature: `Invariants Covered:` in body | Domain invariant link | No — no Project field equivalent | **Keep blocking** | Domain traceability; human-authored; no field substitute. |
| Feature: `Events Affected:` in body | Domain event link | No — no Project field equivalent | **Keep blocking** | Domain traceability; human-authored; no field substitute. |
| Task: `Parent relation` in body | Hierarchy fallback | No — see Feature above | **Keep blocking** (same condition) | Same as Feature parent relation. |
| Task: `Trace IDs:` in body | Domain traceability | Partial — same as Feature | **Keep blocking** (same condition) | Same as Feature Trace IDs. |
| Task: `Command/Query Scope:` in body | Domain command/query link | No — no Project field equivalent | **Keep blocking** | Domain context; human-authored; no field substitute. |
| Bug: severity label or S1–S4 body check | Bug severity classification | No — no Severity Project field; label is canonical | **Keep label check; move body regex to report-only** | `severity:S*` label is canonical. The body regex fallback is noise — if the label is absent, the guard already fires on the label check. |
| Bug: `Regression Test Needed` in body | Quality gate reminder | No — no Project field for this | **Keep blocking** | Test decision is human context; required for quality gate. |

### 1.2 `issue-process-feedback.yml` — report-only comment workflow

All checks mirror `issue-process-guard.yml`. Same inventory applies. The feedback workflow additionally:

- posts/updates a comment on the issue;
- adds/removes `status:needs-info` label.

Specific concern: the `### Project` body section check triggers `status:needs-info` on governance and Epic issues that use a different template structure. This is a false positive. See §4 for recommendations.

### 1.3 Issue templates — required fields that duplicate Project fields

| Template | Field | Current requirement | Duplicates Project field? | Recommended action |
|----------|-------|---------------------|--------------------------|-------------------|
| `epic.yml` | `target_milestone` (dropdown) | Required | Partial — Target Milestone Project field deferred | **Keep for now** — Project Target Milestone field is deferred (Text vs SingleSelect decision pending). Revisit in Phase 2B. |
| `epic.yml` | `project` (input, required) | Required | **Yes** — Project membership | **Make optional** — Project membership is now applied via CLI and tracked in Project fields. Body input adds noise without enforcing actual Project API membership. |
| `epic.yml` | `domains` (multi-select dropdown) | Optional | **Yes** — Domain Project field | **Remove** — Domain is now a Project field applied from `domain:*` labels. Multi-select dropdown in template produces body text that contradicts the canonical label→field flow. |
| `epic.yml` | `trace_scope` (input, required) | Required | No — no Project field for scope narrative | **Keep** — scope narrative is human context. |
| `epic.yml` | `coverage_goal` (textarea, required) | Required | No | **Keep** — business context. |
| `feature.yml` | `target_milestone` (dropdown) | Required | Partial (same as above) | **Keep for now** |
| `feature.yml` | `project` (input, required) | Required | **Yes** | **Make optional** (same rationale as epic) |
| `feature.yml` | `trace_ids` (input, required) | Required | Partial | **Keep** (same TRC-TBD rationale) |
| `feature.yml` | `invariants` (input, required) | Required | No | **Keep** |
| `feature.yml` | `events` (input, required) | Required | No | **Keep** |
| `task.yml` | `target_milestone` (dropdown) | Required | Partial | **Keep for now** |
| `task.yml` | `project` (input, required) | Required | **Yes** | **Make optional** |
| `task.yml` | `trace_ids` (input, required) | Required | Partial | **Keep** |
| `task.yml` | `command_query_scope` (input, required) | Required | No | **Keep** |
| `bug.yml` | `severity` (dropdown, required) | Required | No — label is canonical, but template dropdown is the primary capture mechanism for bugs | **Keep** — bugs may not come from contributors who know the label taxonomy |
| `bug.yml` | `target_milestone` (dropdown) | Required | Partial | **Keep for now** |
| `bug.yml` | `project` (input, required) | Required | **Yes** | **Make optional** |
| `bug.yml` | `regression_test` (dropdown, required) | Required | No | **Keep** |

### 1.4 `pr-process-guard.yml` — blocking checks

| Check | Purpose | Duplicates Project field? | Recommended action |
|-------|---------|--------------------------|-------------------|
| `## Summary` heading | PR context | No | **Keep blocking** |
| `## Related Issues` heading | Issue linkage | No | **Keep blocking** |
| `## Scope / Impact` heading | Change scope and tenant/security/audit review | No | **Keep blocking** |
| `## Validation` heading | Test and command evidence | No | **Keep blocking** |
| `## Traceability` heading | Trace chain | No | **Keep blocking** |
| `## Notes` heading | Risks, rollback, follow-up, documentation, and manual verification notes | No | **Keep blocking** |
| `Trace IDs:` snippet | Trace IDs in PR | Partial — Project Trace IDs field | **Keep blocking** — PR traceability is separate from issue field |
| `Invariants:` snippet | Invariant coverage | No | **Keep blocking** |
| `Events:` snippet | Event coverage | No | **Keep blocking** |
| `Tests added/updated:` snippet | Test evidence | No | **Keep blocking** |
| Project/metadata manual verification note | Project check in PR | **Yes** — project membership is a Project field | **Report-only** — Project v2 metadata is verified by tool output or manual GitHub UI checks, not by a required body snippet |
| `Labels set (...)` snippet | Label checklist | No — labels are canonical sources | **Keep blocking** |
| `Milestone set (...)` snippet | Milestone checklist | No — milestone is canonical | **Keep blocking** |
| `Development links present (...)` snippet | Issue linkage | No | **Keep blocking** |
| `Parent/sub-issue and dependency relations verified (...)` snippet | Hierarchy check | No | **Keep blocking** |
| `Commands run / reason not run:` snippet | Audit trail | No | **Keep blocking** |
| Linked issue reference (Closes/Related) | Issue linkage | No | **Keep blocking** |

---

## 2. Minimal Body Requirements by Issue Type

The following sections are **required in body** because they carry human or contextual content that no Project field can represent.

### Epic

| Section | Required? | Reason |
|---------|-----------|--------|
| Business outcome | **Yes** | Human-authored goal narrative |
| Scope (in/out) | **Yes** | Human-authored boundary definition |
| Epic acceptance criteria | **Yes** | Human-authored completion condition |
| Planned child issues | No (optional) | Body mirror; native sub-issues are first-class. Body list is a planning convenience only. |
| Trace Scope | **Yes** | Traceability to domain workflow chain; no Project field equivalent |
| Coverage Goal | **Yes** | Business chain coverage narrative; no Project field equivalent |
| Required checks (checkboxes) | **Yes** | Governance confirmation; human sign-off |
| **Target milestone (dropdown)** | **Yes — for now** | Deferred to Phase 2B when Target Milestone Project field is resolved |
| **Project (input)** | **No** → make optional | Project membership is tracked via Project field; body input is redundant |
| **Domains (multi-select)** | **No** → remove | Domain is a Project field derived from `domain:*` labels; template dropdown creates noise |

### Feature

| Section | Required? | Reason |
|---------|-----------|--------|
| Parent relation | **Yes** | Hierarchy fallback while native sub-issues are deferred |
| Feature summary | **Yes** | Human-authored context |
| Acceptance criteria | **Yes** | Human-authored completion condition |
| Tenant and role impact | **Yes** | Compliance/multi-tenancy context |
| Test plan | **Yes** | Quality gate |
| Trace IDs | **Yes** | Domain traceability (keep until TRC-TBD resolved and Project field populated) |
| Invariants Covered | **Yes** | Domain invariant traceability; no Project field |
| Events Affected | **Yes** | Domain event traceability; no Project field |
| Governance checks (checkboxes) | **Yes** | Compliance confirmation |
| **Target milestone (dropdown)** | **Yes — for now** | Same as Epic |
| **Project (input)** | **No** → make optional | Same as Epic |

### Task

| Section | Required? | Reason |
|---------|-----------|--------|
| Parent relation | **Yes** | Hierarchy fallback while native sub-issues are deferred |
| Task objective | **Yes** | Human-authored goal |
| Definition of done | **Yes** | Human-authored completion criteria |
| Trace IDs | **Yes** | Domain traceability (same condition as Feature) |
| Command/Query Scope | **Yes** | Domain command/query link; no Project field |
| **Target milestone (dropdown)** | **Yes — for now** | Same as Epic |
| **Project (input)** | **No** → make optional | Same as Epic |

### Bug

| Section | Required? | Reason |
|---------|-----------|--------|
| Severity (dropdown) | **Yes** | Bug triage — bugs may not have labels pre-triage |
| Environment | **Yes** | Reproduction context |
| Module/feature | **Yes** | Reproduction context |
| Steps to reproduce | **Yes** | Reproduction context |
| Expected behavior | **Yes** | Context |
| Actual behavior | **Yes** | Context |
| Regression Test Needed (dropdown) | **Yes** | Quality gate |
| Affected issue (optional) | No | Body fallback for relationship |
| Tenant context | No (optional) | Context when relevant |
| Trace IDs | No (optional) | Only when bug maps to a known domain workflow |
| Broken Invariant | No (optional) | Only when known |
| Attachments | No (optional) | Evidence |
| **Target milestone (dropdown)** | **Yes — for now** | Same as Epic |
| **Project (input)** | **No** → make optional | Same as Epic |

---

## 3. Project-Field-First Execution Intake Rule

When an executor (human or AI) receives an issue number, the intake reading order is:

1. **Project fields** — planning metadata: Work Type, Priority, Domain, Size, Target Milestone (when populated), Trace IDs (when populated), Readiness, Risk, Owner Role, Team, Iteration, Quarter.
2. **Issue body** — human context: objective/goal, acceptance criteria, risks, implementation notes, traceability narrative, domain notes. Body sections are context, not planning metadata.
3. **Parent/related issues** — hierarchy and dependencies: read parent epic/feature for scope and constraints; read blocking/blocked-by relations for sequencing.
4. **Repository docs/config** — process rules: `docs/process/project-management/`, `scripts/github/*.flowos.json`, `docs/architecture/`.

### Drift rule

If a Project field is empty while a fallback label or body section for the same dimension exists, that is **drift** — not an acceptable state.

- Empty Work Type field when `type:*` label is present → drift.
- Empty Priority field when `priority:*` label is present → drift.
- Empty Domain field when `domain:*` label is present → drift.
- Empty Size field when `size:*` label is present → drift.
- Empty Owner Role field when `domain:*` label is present and domain maps to a role → drift.
- Empty Team field when `domain:*` label is present and domain maps to a team → drift.

Planning must use Project fields first. Body parsing for planning metadata is only appropriate during drift detect/plan to identify gaps.

### What body parsing is for

Body content is for:
- understanding what the issue is trying to achieve;
- reading acceptance criteria;
- reading risk and rollback notes;
- reading domain-specific implementation notes;
- reading traceability narrative (Trace Scope, Coverage Goal).

Body content is **not** the planning metadata source when Project fields are populated.

---

## 4. Workflow Change Recommendations

### 4.1 Changes that can safely move from blocking to report-only

| Check | File | Why safe to reduce |
|-------|------|--------------------|
| `### Project` body section check | `issue-process-guard.yml`, `issue-process-feedback.yml` | Project membership is now applied via CLI and tracked in Project fields. Body `### Project` section is a workaround artifact. A real Project membership check requires querying the Project API, which the guard does not do. Blocking on a body heading is false precision. |
| Bug severity body regex fallback | `issue-process-guard.yml`, `issue-process-feedback.yml` | The guard already checks `severity:S*` label. Body regex is a redundant fallback that fires when the label is absent — but if the label is absent the label check already fails. Body regex adds no signal. |
| PR Project v2 metadata body snippet | `pr-process-guard.yml` | Project assignment in a PR body is a text checklist, not a verified state check. The Project field is the canonical state; unresolved Project v2 metadata should be reported as `Manual Verification Required`. |

### 4.2 Checks that must remain blocking

- `type:*` label — canonical source for Work Type field.
- `priority:*` label — canonical source for Priority field.
- GitHub milestone set (direct check, not body text) — release assignment.
- All body sections listed as required in §2 above.
- All current PR template headings and traceability/validation snippets; Project v2 metadata remains report-only/manual-verification unless automation verifies it directly.

### 4.3 Project field checks to add later (deferred)

After guard workflows gain GitHub Project API read access:

| Future check | When |
|---|---|
| Verify issue is a member of FlowOS Roadmap project | After `project assign` command or equivalent is stable |
| Verify Work Type / Priority / Domain are populated in Project | After Phase 2B Project field operations are stable |

These require `read:project` or `project` scope in the workflow's GitHub App/token. Do not add now.

### 4.4 Role of each workflow going forward

**`issue-process-guard.yml`** — keep as minimal blocking gate.

- Should block only on checks where a truly absent signal prevents delivery triage: missing type label, missing priority label, missing milestone, missing required body sections (see §2).
- Should NOT block on `### Project` body heading — this is not a delivery gate.
- Should NOT block on `no-milestone` body text — check `issue.milestone` directly.

**`issue-process-feedback.yml`** — should become the primary report-only guidance workflow.

- Should post/update an explanatory comment rather than fail the check.
- The `status:needs-info` label add should be scoped to `opened` events only (Wave 2 W2-2).
- The `### Project` section requirement should be removed or scoped by issue type (Wave 2 W2-1).
- Over time, as Project fields replace body planning metadata, this workflow can evolve to check field population rather than body regex.

**`pr-process-guard.yml`** — keep aligned to `.github/pull_request_template.md`.

- Require only headings and snippets that exist in the current PR template.
- Treat Project v2 metadata as report-only/manual-verification unless automation verifies it directly.

### 4.5 Epic/governance `### Project` body check — specific decision

The current guard requires `### Project\n` in every issue body. This fires on Epic issues and governance issues that predate the template field. Options:

- **Option A (recommended for next PR):** Remove `### Project` body check entirely from both guard and feedback workflows. Project membership is now verified via Project field membership, not body text.
- **Option B:** Scope to `[Feature]`, `[Task]`, `[Bug]` only (exclude `[Epic]` and untyped governance issues). This is Wave 2 W2-1 as previously planned.
- **Option C:** Keep current behavior. Not recommended — adds false positives and body bloat.

Recommendation: **Option A** is now correct given Phase 2A completion. The body `### Project` check served as a proxy for "is this issue in the project?" before the Project field was populated. Phase 2A resolved this. The body check adds no value and creates noise.

---

## 5. Open Decisions

| ID | Question | Blocks |
|----|---------|--------|
| PF-1 | Remove `### Project` body check entirely (Option A) vs. scope by issue type (Option B)? | Next guard PR |
| PF-2 | Make `project` input field optional in all templates? This is a documentation-only change; the field was never enforced by GitHub template machinery in a way that blocks submission. | Template PR |
| PF-3 | Remove `domains` multi-select from Epic template? It conflicts with the label→field canonical flow. | Template PR |
| PF-4 | Change `no-milestone` guard check from body text scan to `issue.milestone == null` check? This is a small guard behavior fix. | Next guard PR |
| PF-5 | When should `issue-process-feedback.yml` become the sole guidance mechanism (retire `issue-process-guard.yml` as a separate workflow — Wave 4 W4-1)? | After Wave 2 stable |

---

## 6. Canonical Owner Role and Team Taxonomy (Phase 2B)

Defined in `tools/FlowOS.Tools.GitHub/Defaults/ProjectFieldDefaults.cs` (canonical, tool-embedded). Inferred automatically from `domain:*` labels by the CLI. Manually assignable options are noted.

### Owner Role

| Value | Inferred from | Notes |
|---|---|---|
| `Architect` | `domain:architecture` | |
| `Platform Engineer` | `domain:platform`, `domain:auth`, `domain:security` | |
| `Domain Engineer` | All product domain labels | scheduling, booking, crm, payments, ui, etc. |
| `QA/Test Engineer` | `domain:quality` | |
| `Technical Writer` | `domain:documentation` | |
| `Delivery Owner` | — | Manual only — delivery management |
| `Reviewer` | — | Manual only — review assignments |

### Team

| Value | Inferred from | Notes |
|---|---|---|
| `Platform` | `domain:platform`, `domain:architecture`, `domain:auth`, `domain:security` | |
| `Product` | All product domain labels | |
| `Quality` | `domain:quality` | |
| `Documentation` | `domain:documentation` | |
| `Governance` | — | Manual only — governance/process issues |

For the manual GitHub Project option configuration steps, see [`project-field-taxonomy-setup.md`](./project-field-taxonomy-setup.md).

---

## 7. What This Policy Does NOT Change

- Issue body mutation. No body rewriting in this pass.
- Label taxonomy or label application.
- Trace ID replacement. Placeholder semantics are defined in `issue-traceability-rules.md`, but replacing existing `TRC-TBD-*` values remains a separate planning/apply pass.
- Native sub-issue hierarchy. Native links are the canonical hierarchy and are created by `flowos-github relation ensure`/`repair` (NativePreferred, #1199); this field-first planning policy does not itself apply them.
- Scheduled workflow behavior.

---

## References

- `github-workflow-policy-audit.md` — Per-workflow classification (pre-Phase 2A)
- `github-workflow-simplification-roadmap.md` — Wave 1–4 roadmap; Wave 2 items W2-1 and W2-2 are prerequisites
- `issue-traceability-rules.md` — Trace ID format, placeholder, graph, coverage, and release-readiness policy
- `governance-documentation-review.md` — Cross-doc findings, including F-10 (TRC-TBD policy)
- `tools/FlowOS.Tools.GitHub/Defaults/ProjectFieldDefaults.cs` — Canonical Project field definitions (tool-embedded)
- `scripts/github/project-fields.flowos.json` — Optional override shim for project field definitions
- `project-field-taxonomy-setup.md` — Manual GitHub Project option configuration steps
- Issue #197 — Phase 2B taxonomy alignment
- Issue #194 — parent task
- Issue #183 — workflow/process policy parent
- Issue #192 — Phase 2A apply implementation
