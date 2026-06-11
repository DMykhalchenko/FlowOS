# GitHub Workflow Policy Audit

Trace ID: TRC-PROC-GITHUB-AUDIT-001


> **Superseded:** All GitHub Actions workflows were removed in issue #632. Scheduled automation now runs via `flowos-github daemon`. This document is retained as historical record only.

**Date:** 2026-06-01  
**Task:** #183 — Classify and simplify GitHub Actions workflow policy  
**Related:** #180 (epic), #181 (feature), #182 (task)

## Objective

Classify current `.github/workflows/**` into a report-first governance model:

```text
Workflow
  -> collects state
  -> publishes reports/artifacts

Human / AI review
  -> analyzes report
  -> plans changes

flowos-github
  -> applies explicitly approved changes only
```

## Current Inventory

| Workflow | Trigger(s) | Current behavior | Mutation | Classification |
| --- | --- | --- | --- | --- |
| `pr-ci.yml` | `pull_request`, `push main` | PR body validation, restore/build/test/format, coverage artifacts | No | KEEP AS BLOCKING VALIDATION |
| `podman-smoke.yml` | `pull_request`/`push main` (path-filtered), `workflow_dispatch` | Container build/config smoke checks | No | KEEP AS BLOCKING VALIDATION |
| `flowos-governance-audit.yml` | `schedule` (daily), `workflow_dispatch` | Builds/tests `FlowOS.Tools.GitHub`, runs `flowos-github process audit` + `process re-evaluate --apply --confirm`, uploads artifacts | Yes (`issues: write` for label removal) | KEEP — SAFE MUTATION (stale label removal only) |
| `issue-process.yml` | `issues` opened/edited/reopened | Validates issue body/labels/milestone, comments feedback, applies/removes `status:needs-info`, fails check | Yes (`issues: write`) | NEEDS OWNER DECISION (mutation on event-driven trigger) |

## Per-Workflow Recommendations

### `pr-ci.yml`

- Keep as blocking validation.
- Rationale: Protects build/test/format and PR contract quality. This is delivery safety, not governance mutation.
- Follow-up: none required for policy alignment.

### `podman-smoke.yml`

- Keep as blocking validation.
- Rationale: Guards container runtime baseline used by deployment/dev environments.
- Follow-up: none required for policy alignment.

### `flowos-governance-audit.yml`

- Keep with safe mutation (stale label removal only).
- Rationale: `process audit` remains report-only. `process re-evaluate --apply --confirm` removes `status:needs-info` from issues that now pass all body-field checks — this is non-destructive and idempotent. Issues with genuine gaps are left unchanged; the run reports them.
- Mutation scope: `issues: write` permission for label removal only. No issue body or content is mutated.
- Follow-up: none required.

### `issue-process.yml`

- Current state conflicts with strict report-first mutation policy because it mutates labels/comments on issue events.
- Recommendation: split responsibilities:
  - keep validation as advisory/blocking signal (read-only mode);
  - move any mutation-capable behavior to explicit `workflow_dispatch` or direct `flowos-github ... --apply --confirm` execution.
- Owner decision needed:
  1. Keep inline mutation behavior (current model), or
  2. Convert to report-only on `issues` trigger + add separate manual apply path.

## Blocking vs Advisory Policy

- Blocking workflows (must pass): `pr-ci.yml`, `podman-smoke.yml`.
- Advisory/report workflows: `flowos-governance-audit.yml`.
- Governance mutation workflows: must be manual (`workflow_dispatch`) and require explicit confirmation.

## Report-Only Policy

- Scheduled workflows are report-only by default.
- Output must be evidence-first: markdown summary + JSON/MD artifacts.
- Report workflows must not call mutation commands (`--apply`, label edits, project field writes).

## Mutation Policy

- Mutations are never automatic on scheduled or event-driven background triggers.
- Mutation actions require one of:
  - explicit local CLI invocation by owner/reviewer;
  - dedicated `workflow_dispatch` workflow with explicit confirmation input.
- Mutation scope must be minimal and auditable per run.

## Duplication vs `FlowOS.Tools.GitHub`

- `flowos-governance-audit.yml`: aligned; delegates governance audit to CLI (no duplication).
- `issue-process.yml`: inline validation/mutation logic is not currently delegated to `FlowOS.Tools.GitHub`.
  - This is acceptable short-term.
  - Long-term option: extract policy checks to CLI command and keep workflow as runner only.

## Recommended Follow-Up Changes

1. Decide policy for `issue-process.yml` mutation behavior (keep or split into report/apply paths).
2. If split is approved:
   - keep `issue-process.yml` read-only validation/comment guidance only;
   - add `workflow_dispatch`-only apply workflow for approved mutation operations.
3. Consider CLI command `flowos-github workflow audit` to reduce manual classification drift.
4. Re-run this audit after any workflow topology change and update this document in the same PR.

## Acceptance Checklist Mapping (#183)

- Workflow inventory documented: Yes.
- Each workflow classified: Yes.
- Blocking vs advisory policy documented: Yes.
- Report-only policy documented: Yes.
- Mutation policy documented: Yes.
- `FlowOS.Tools.GitHub` duplication identified: Yes.
- Follow-up changes listed: Yes.
- No automatic mutation introduced: Yes (documentation-only change).
