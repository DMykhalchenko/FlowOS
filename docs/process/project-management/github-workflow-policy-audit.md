# GitHub Workflow Policy Audit

**Date:** 2026-05-31
**Task:** #183 — Classify and simplify GitHub Actions workflow policy
**Related:** #180 (epic), #181 (taxonomy policy), #182 (backlog audit)
**Status:** First pass — pending owner review

## Classification Rules

| Class | Meaning |
| ----- | ------- |
| KEEP AS BLOCKING | Protects build/test/security checks; must pass before merge |
| REPORT-ONLY | Publishes artifacts; never mutates GitHub state |
| WORKFLOW_DISPATCH ONLY | Mutation-capable; manual trigger with explicit confirmation required |
| REMOVE / REPLACE | Duplicated by `flowos-github`; safe to retire |
| NEEDS OWNER DECISION | Ambiguous trigger, mutation scope, or high-risk behavior |

## Workflow Inventory

### `ci-baseline.yml` — KEEP AS BLOCKING

- Triggers: `pull_request`, `push` to `main`
- Actions: restore → build → test → format check → coverage summary
- Permissions: `contents: read`
- Assessment: Correct blocking gate. No mutation. No changes needed.

### `pr-process-guard.yml` — KEEP AS BLOCKING

- Triggers: `pull_request` (opened, edited, synchronize, reopened)
- Actions: validates PR body against required headings and linked issue reference
- Permissions: `contents: read`, `pull-requests: read`
- Assessment: Correct process enforcement. Read-only. No changes needed.

### `issue-process-guard.yml` — KEEP AS BLOCKING (advisory, non-blocking)

- Triggers: `issues` (opened, edited, reopened)
- Actions: validates issue body/labels/milestone; fails step if missing required fields
- Permissions: `contents: read`, `issues: read`
- Assessment: Read-only validation; does not post comments or mutate.
- Improvement: Pin `actions/github-script` to SHA (currently uses `@v8` floating tag).

### `issue-process-feedback.yml` — NEEDS OWNER DECISION

- Triggers: `issues` (opened, edited, reopened)
- Actions: posts/updates a feedback comment; adds/removes `status:needs-info` label
- Permissions: `contents: read`, `issues: write` (**mutating**)
- Assessment: This workflow mutates GitHub state on every issue event. It is appropriate for early-submission guidance but currently adds `status:needs-info` to governance issues (#180–#183) because their bodies lack a `### Project` section. The `### Project` section requirement may need scoping by issue type.
- Decisions needed (see OD-4 in recovery plan):
  1. Should `### Project` be required for `[Epic]` and governance issues, or only for `[Feature]`/`[Task]`/`[Bug]`?
  2. Should `status:needs-info` be applied only on `opened` events, not `edited`?
  3. Should the feedback comment format be tightened (currently uses template literal indentation that produces leading whitespace in comments)?

### `flowos-governance-audit.yml` — REPORT-ONLY (correctly implemented)

- Triggers: `schedule` (04:00 UTC daily), `workflow_dispatch`
- Actions: builds CLI, runs `flowos-github backlog normalize`, uploads `.tmp/flowos/**` artifact, injects summary into step summary
- Permissions: `contents: read`, `issues: read`, `pull-requests: read`
- Assessment: Correctly implemented as report-only. No mutations. No `--apply` or `--confirm` flags.
- Minor improvements:
  - Add `dotnet test` step before the audit step to catch regressions during scheduled run (Wave 1, W1-4).
  - GraphQL warnings resolved in #184 (2026-05-31) — no longer appear in logs.

### `podman-smoke.yml` — KEEP AS BLOCKING

- Triggers: `pull_request`/`push` to `main` on container-related paths; `workflow_dispatch`
- Actions: builds container image with podman, validates compose config
- Permissions: not explicitly set (inherits `contents: read` default)
- Assessment: Correct container smoke test. No mutation.
- Improvement: Pin `actions/checkout@v4` to SHA (currently uses floating tag).

## Summary Table

| Workflow | Classification | Changes Needed |
| -------- | -------------- | -------------- |
| `ci-baseline.yml` | KEEP AS BLOCKING | None |
| `pr-process-guard.yml` | KEEP AS BLOCKING | None |
| `issue-process-guard.yml` | KEEP AS BLOCKING (advisory) | Pin `actions/github-script` SHA |
| `issue-process-feedback.yml` | NEEDS OWNER DECISION | Clarify `### Project` scope; fix comment indentation |
| `flowos-governance-audit.yml` | REPORT-ONLY | Consider adding `dotnet test` step |
| `podman-smoke.yml` | KEEP AS BLOCKING | Pin `actions/checkout` SHA |

## Policy Rules

1. **Scheduled workflows must not mutate GitHub state.** Only `flowos-governance-audit.yml` is scheduled; it is report-only. Correct.
2. **Mutation workflows must be `workflow_dispatch` only** with explicit `--apply --confirm` flags. No mutation workflows currently exist in the scheduled tier. Correct.
3. **Workflows must not duplicate `FlowOS.Tools.GitHub` logic.** No duplication found. Process guards use inline JS checks; governance audit delegates to CLI. Correct.
4. **PowerShell scripts are thin launchers only.** No PowerShell in any current workflow. Correct.
5. **Blocking checks** are `ci-baseline.yml` and `pr-process-guard.yml`. Correct.

## Open Decisions (for owner)

| ID | Question |
| -- | -------- |
| WF-1 | Should `issue-process-feedback.yml` scope `### Project` requirement by issue type? |
| WF-2 | Pin `podman-smoke.yml` `actions/checkout@v4` to SHA? |
| WF-3 | Add `dotnet test` step to `flowos-governance-audit.yml`? |
| WF-4 | Create a `WORKFLOW_DISPATCH ONLY` workflow for safe apply commands (`relation repair --apply --confirm`, `label sync`, `milestone normalize --apply --confirm`)? Currently these are CLI-only with no workflow entry point. |

## No Deletions in This Pass

No workflows are deleted or disabled in this audit pass.
All identified improvements require explicit owner review before implementation.
