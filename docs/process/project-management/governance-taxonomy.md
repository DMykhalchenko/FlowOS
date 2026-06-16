# FlowOS Governance Taxonomy and Backlog Normalization Policy

**Date:** 2026-06-02
**Related:** #181 (feature), #180 (epic)
**Status:** Canonical — supersedes draft policies in issue comments.

This document is the single authoritative reference for FlowOS governance taxonomy and backlog normalization policy. All governance tooling and workflows are derived from the definitions here and the local config files listed in the [Required Config Files](#required-local-governance-config-files) section.

---

## Canonical Label Taxonomy

**Canonical source:** `tools/FlowOS.Tools.GitHub/Defaults/LabelDefaults.cs` (tool-embedded)
**Optional override shim:** `scripts/github/label-taxonomy.flowos.json` (used only when present; tool defaults apply when absent)
**Human reference:** `docs/process/project-management/label-taxonomy.md`

### Format rule

All canonical labels use compact format: `type:feature`, `priority:P1`, `severity:S2`, `status:blocked`, `domain:platform`. No spaces around the colon. Priority and severity use capital letter prefix (`P`, `S`).

### Label groups

| Group | Labels | Notes |
|-------|--------|-------|
| type | `type:epic`, `type:feature`, `type:task`, `type:bug`, `type:chore` | Required on every issue |
| priority | `priority:P0`, `priority:P1`, `priority:P2`, `priority:P3` | Required on every issue |
| severity | `severity:S1`, `severity:S2`, `severity:S3`, `severity:S4` | Required on `type:bug` issues |
| status | `status:blocked`, `status:needs-info` | Applied by workflows or explicitly |
| domain | `domain:platform`, `domain:crm`, `domain:scheduling`, `domain:booking`, `domain:attendance`, `domain:memberships`, `domain:payments`, `domain:notifications`, `domain:gamification`, `domain:shop`, `domain:analytics`, `domain:auth`, `domain:ui`, `domain:integrations` | Required on every issue |
| size (optional) | `size:XS`, `size:S`, `size:M`, `size:L`, `size:XL` | Used for effort estimation |
| cross-cutting | `tenant`, `security`, `gdpr`, `audit`, `tech-debt`, `good-first-issue`, `needs-decision` | Applied where relevant |

### Color and description standard

The tool's embedded defaults in `Defaults/LabelDefaults.cs` are canonical for colors and descriptions. The `flowos-github label sync` command applies them to GitHub. The `label-taxonomy.flowos.json` file is an optional override shim — if absent, the tool uses its embedded defaults. Future label additions must be made in `Defaults/LabelDefaults.cs` first (and optionally mirrored to the shim), then synced.

---

## Legacy Label Taxonomy Mapping

The following legacy labels are present in the repository for historical reasons. They must not be used on new issues.

| Legacy format | Canonical equivalent | Status |
|---------------|----------------------|--------|
| `priority: high` (with space) | `priority:P1` | Present in repo; no open issue usage |
| `priority: medium` (with space) | `priority:P2` | Present in repo; no open issue usage |
| `priority: critical` | `priority:P0` | Present in repo; no open issue usage |
| `priority: low` | `priority:P3` | Present in repo; no open issue usage |
| `priority:high` | `priority:P1` | Removed from all issues (PR #186) |
| `priority:medium` | `priority:P2` | Removed from all issues (PR #186) |
| `type: feature` (with space) | `type:feature` | Present in repo; not assigned to open issues |
| `type: task` (with space) | `type:task` | Present in repo; not assigned to open issues |
| `type: bug` (with space) | `type:bug` | Present in repo; not assigned to open issues |
| `type: epic` (with space) | `type:epic` | Present in repo; not assigned to open issues |
| `status: blocked` (with space) | `status:blocked` | Present in repo; no open issue usage |
| `area:*` labels | `domain:*` | Present in repo; no open issue usage |
| GitHub defaults (`bug`, `enhancement`, etc.) | Not mapped | Kept; do not use on new issues |

### Legacy label cleanup policy

1. **Do not delete** legacy labels automatically. Deletion is irreversible.
2. Before deletion, verify zero usage across all issues (open and closed) using `gh label list` and `gh issue list --label`.
3. Issue-level cleanup (remove legacy label, ensure canonical label is present) is safe and additive.
4. Repository-level label deletion requires an explicit cleanup PR with a pre-deletion verification log as evidence.

---

## Milestone Roadmap Configuration Policy

**Canonical source:** `tools/FlowOS.Tools.GitHub/Defaults/MilestoneDefaults.cs` (tool-embedded)
**Optional override shim:** `scripts/github/milestones.flowos.json` (used only when present; tool defaults apply when absent)
**Human reference:** `docs/process/project-management/milestones-roadmap.md`

### Canonical milestones

| Milestone | Target date | Scope summary |
|-----------|-------------|---------------|
| M0 - Foundation & Pre-MVP Setup | 2026-06-30 | Solution skeleton, auth baseline, tenant foundation, CI |
| M1 - Core Operations MVP | 2026-08-31 | CRM, scheduling, booking, attendance, notifications |
| M2 - Payments & Memberships | 2026-10-31 | Membership lifecycle, LiqPay integration, payment audit |
| M3 - Engagement, Shop, Analytics | 2026-12-15 | Gamification, shop, analytics, SEO/GEO readiness |
| M4 - SaaS Hardening | 2027-02-28 | Tenant admin, observability, security/GDPR maturity |

### Policy

- Every issue must be assigned to a milestone.
- Milestone dates are planning targets and may be revised via an explicit update with owner approval.
- Milestone configuration is updated in `tools/FlowOS.Tools.GitHub/Defaults/MilestoneDefaults.cs` first (and optionally mirrored to `milestones.flowos.json`); GitHub milestone is then synced via `flowos-github milestone normalize --apply --confirm` after owner review.
- Do not create ad-hoc GitHub milestones outside this config.

---

## Project Assignment Policy

**Project:** FlowOS Roadmap (GitHub Projects v2)

### Rules

1. Every active issue must be assigned to the FlowOS Roadmap project.
2. Issues #174 and #175 are the only known exceptions as of 2026-06-02 (tool gap — `project assign` command not yet implemented).
3. No scheduled workflow may automatically assign issues to projects.
4. Assignment is performed manually via GitHub UI or via a future `flowos-github project assign` CLI command (not yet implemented — tracked in #174).

---

## Project Field Policy

**Canonical source:** `tools/FlowOS.Tools.GitHub/Defaults/ProjectFieldDefaults.cs` (tool-embedded)
**Optional override shim:** `scripts/github/project-fields.flowos.json` (used only when present; tool defaults apply when absent)

### Canonical field mapping

| Label / metadata source | Project field | Notes |
|-------------------------|---------------|-------|
| `priority:P*` label | Priority | SingleSelect |
| `size:*` label | Size | SingleSelect |
| `domain:*` label | Domain | SingleSelect |
| `type:*` label | Work Type | SingleSelect |
| Issue milestone | Target Milestone | Text mirror of milestone title |
| Issue body `Trace IDs:` section | Trace IDs | Text |
| `risk:*` label or body Risk section | Risk | SingleSelect — ManualOnly |
| Status label or body Readiness section | Readiness | SingleSelect — ManualOnly |
| Assignee / team config | Owner Role / Team | ManualOnly |

### Apply classification

| Field | Classification | Reason |
|-------|----------------|--------|
| Work Type, Priority, Domain, Size | SafeToApply | Directly derivable from labels |
| Target Milestone | RequiresConfirmation | Text vs SingleSelect format decision pending |
| Trace IDs | RequiresConfirmation | TRC-TBD placeholders must be resolved first |
| Readiness, Risk, Owner Role, Team, Iteration, Quarter | ManualOnly | No inference rule; requires human judgment |

### Mutation policy

1. Project fields are never set automatically or on event-driven triggers.
2. Sequence: `flowos-github project fields detect` → `project fields plan` → dry-run review → `project fields apply --plan ... --confirm`.
3. The `--confirm` flag is always required for apply.
4. Phase 2A (Work Type, Priority, Domain, Size) is complete as of 2026-06-01 (#192).
5. Phase 2B (Target Milestone, Trace IDs, remaining ManualOnly fields) is deferred pending owner decisions.

---

## Parent Relation and Body Mirror Policy

**Config file (authoritative):** `scripts/github/backlog-map.flowos.json`

### Two-tier relation model

| Tier | Mechanism | Status |
|------|-----------|--------|
| Primary | GitHub native sub-issue links (first-class `Sub-issues` relation) | Created by `flowos-github relation ensure` / `relation repair` (default `--relation-mode NativePreferred`) and treated as the source of truth by `relation audit` (#1199) |
| Fallback | Body mirror: `Parent relation: #N` line in issue body | Human-readable mirror only; never satisfies the relation on its own |

### Policy

1. `backlog-map.flowos.json` is the local source of truth for all parent/child hierarchy.
2. Native sub-issue links are the canonical relation. `relation audit` reports a pair as `Missing` (repairable) when only a body mirror exists — a body mirror alone no longer counts as present (#1199).
3. Body mirror is a human-readable fallback only. `relation ensure` / `repair` default to `NativePreferred`: they create the native sub-issue link and fall back to a body mirror only when the native call cannot be made (`NativeOnly` fails hard instead; `BodyMirrorOnly` keeps the legacy text-only behaviour).
4. New parent/child relations must be added to `backlog-map.flowos.json` first, then applied via `flowos-github relation repair --apply --confirm`.
5. Never mutate body mirrors or sub-issue links without first consulting the backlog-map config.

---

## Report-First Workflow Policy

### Principle

GitHub state is a projection. All governance decisions begin with a report, not a mutation.

```text
flowos-github [command]           → produces report/artifact (no mutation)
Human / AI reviews report         → decides what to apply
flowos-github [command] --apply --confirm  → applies exactly the approved set
```

### Scheduled workflows

- Scheduled workflows are report-only by default.
- Scheduled workflows must not call `--apply`, `--confirm`, label edits, or project field writes.
- Exception: `flowos-governance-audit.yml` runs `process re-evaluate --apply --confirm` for stale `status:needs-info` label removal only. This is non-destructive and idempotent.

### Event-driven workflows

- Event-driven workflows may validate and comment (advisory), but label mutation on event triggers requires owner review of the specific workflow (see `issue-process.yml` decision in [Blocking vs Advisory](#blocking-vs-advisory-workflow-policy)).

### Report artifacts

Every governance report run must emit:
- A markdown summary (human-readable).
- A JSON artifact (machine-readable, for plan-apply cycles).
- Exit 0 on success; exit 1 on tool failure; exit 2 only if `--strict` flag is passed.

---

## Blocking vs Advisory Workflow Policy

**Reference:** `docs/process/project-management/github-workflow-policy-audit.md`

| Workflow | Classification | Mutation | Notes |
|----------|----------------|----------|-------|
| `pr-ci.yml` | **Blocking** | No | Protects build/test/format; must pass for merge |
| `podman-smoke.yml` | **Blocking** | No | Guards container runtime baseline |
| `flowos-governance-audit.yml` | **Advisory** | Safe (stale label removal only) | Scheduled; report-first; `issues: write` for label removal only |
| `issue-process.yml` | **Advisory** (owner decision pending) | Yes (`issues: write`) | Mutation on event trigger — pending owner decision to split into read-only validate + explicit apply |

### Policy rules

1. Only `pr-ci.yml` and `podman-smoke.yml` are blocking (required to pass before merge).
2. Governance workflows are advisory by default; their failures do not block merge.
3. Any workflow introducing new mutation capability requires owner approval and must not run on a schedule or event trigger without an explicit `workflow_dispatch` or `--confirm` gate.

---

## Safe Apply Policy

All mutations follow this sequence:

1. **Detect** — run the appropriate `flowos-github` detect/audit command. No changes made.
2. **Plan** — run the plan command to classify each finding as `SafeToApply`, `RequiresConfirmation`, or `ManualOnly`.
3. **Dry-run** — run the apply command without `--confirm`. Verify the planned changes match expectations.
4. **Review** — owner (or authorized reviewer) reviews the dry-run output.
5. **Apply** — run the apply command with `--confirm`. Commit the result.

### Hard rules

- `--apply --confirm` is always required for mutations. No command may mutate state without both flags.
- No automatic mutation on schedule or event trigger (except stale `status:needs-info` removal in `flowos-governance-audit.yml`).
- Destructive actions (label deletion, issue deletion, relation removal) require a dedicated PR with evidence of zero usage.
- Scope of each apply run must be minimal and auditable (one category of change per run).

---

## Required Local Governance Config Files

| Artifact | Purpose | Authoritative for |
|----------|---------|-------------------|
| `tools/FlowOS.Tools.GitHub/Defaults/LabelDefaults.cs` | Canonical label definitions (name, color, description) | All label sync operations |
| `tools/FlowOS.Tools.GitHub/Defaults/MilestoneDefaults.cs` | M0–M4 milestone roadmap | Milestone normalization |
| `tools/FlowOS.Tools.GitHub/Defaults/ProjectFieldDefaults.cs` | FlowOS Roadmap project field definitions and valid options | Project field detect/plan/apply |
| `scripts/github/backlog-map.flowos.json` | Canonical parent/child hierarchy | Relation repair and drift detection |
| `scripts/github/flowos-github.config.json` | CLI global config (owner, repo, project) | All `flowos-github` commands |
| `scripts/github/label-taxonomy.flowos.json` | Optional override shim for label definitions | Override only — absent = tool defaults apply |
| `scripts/github/milestones.flowos.json` | Optional override shim for milestone roadmap | Override only — absent = tool defaults apply |
| `scripts/github/project-fields.flowos.json` | Optional override shim for project field definitions | Override only — absent = tool defaults apply |

These files must be kept in sync with the corresponding GitHub state. Config is the source of truth; GitHub is the projection.

---

## Follow-Up Implementation Tasks

| ID | Task | Tracking issue | Priority |
|----|------|----------------|----------|
| FU-1 | Implement `flowos-github project assign` command | #174 | P2 |
| FU-2 | Assign issues #174 and #175 to FlowOS Roadmap project (manual) | #174 | P2 |
| FU-3 | Decide Target Milestone field type (Text vs SingleSelect) and apply | #174 | P2 |
| FU-4 | Resolve `TRC-TBD-*` placeholder Trace IDs according to `issue-traceability-rules.md`; apply Trace IDs field | #174 | P2 |
| FU-5 | Define inference rules for Readiness, Risk, Owner Role, Team fields | #174 | P3 |
| FU-6 | Implement `flowos-github relation apply --native` for native sub-issue links | deferred | P3 |
| FU-7 | Decide `issue-process.yml` mutation model (keep inline or split report/apply) | #183 | P2 |
| FU-8 | Delete legacy repository labels after zero-usage verification (`type: *`, `priority:high/medium`) | dedicated PR | P3 |
| FU-9 | Implement Phase 2B project field apply for deferred ManualOnly fields | #174 | P3 |

---

## Related Documentation

- `docs/process/project-management/label-taxonomy.md` — canonical label list (human-readable)
- `docs/process/project-management/milestones-roadmap.md` — milestone definitions
- `docs/process/project-management/github-workflow-policy-audit.md` — per-workflow classification detail
- `docs/process/project-management/github-management-automation.md` — CLI command reference
- `docs/process/project-management/issue-traceability-rules.md` — Trace ID strategy, trace graph model, coverage rules, and release traceability requirements
