# GitHub Workflow Simplification Roadmap

**Date:** 2026-06-01  
**Related:** #183, #182, #181, #180  
**Based on:** `github-workflow-policy-audit.md`

## Operating Model

```text
Workflow  -> collect state, validate, publish reports/artifacts
Human/AI  -> review results and decide
flowos-github -> apply approved mutations explicitly
```

- Scheduled workflows: report-only.
- Blocking workflows: build/test/security/runtime guardrails only.
- Mutation workflows: manual only (`workflow_dispatch` or local CLI with explicit apply confirmation).

## Current Workflow Set

| Workflow | Role | Policy Class |
| --- | --- | --- |
| `pr-ci.yml` | PR contract + build/test/format + coverage artifacts | KEEP AS BLOCKING |
| `podman-smoke.yml` | Container/runtime smoke gate | KEEP AS BLOCKING |
| `flowos-governance-audit.yml` | Scheduled governance reporting | KEEP AS REPORT-ONLY |
| `issue-process.yml` | Issue validation + feedback + label mutation | NEEDS OWNER DECISION |

## Wave 1 — Policy Alignment (no risky mutations)

### W1-1: Confirm canonical classes per workflow

- Record current classification in `github-workflow-policy-audit.md`.
- Ensure no stale references to removed/renamed workflows remain in process docs.

### W1-2: Keep scheduled audit report-only

- Preserve `flowos-governance-audit.yml` as non-mutating.
- Keep artifact publishing (`.tmp/flowos/**`) for reviewer evidence.

### W1-3: Preserve blocking safety gates

- Keep `pr-ci.yml` and `podman-smoke.yml` as required checks.
- Do not add governance mutation logic to these workflows.

## Wave 2 — Resolve `issue-process.yml` behavior (owner decision required)

### W2-1: Decide mutation model for issue workflow

Decision:
- Option A: keep current event-driven mutation (label/comment updates on issue events).
- Option B (recommended): split into report-first path:
  - keep issue-event validation/guidance as read-only or advisory behavior;
  - move all mutation-capable operations to explicit manual apply path.

Recommendation: **Option B** to align with report-first governance and reduce background automation side effects.

### W2-2: If Option B is chosen, implement split

- Adjust `issue-process.yml` to avoid automatic mutation on event triggers.
- Add clear summary output for missing fields/policy breaches.
- Keep failure mode only where blocking behavior is intentionally required.

## Wave 3 — Manual apply workflow entry point (optional)

### W3-1: Add `workflow_dispatch`-only governance apply workflow

- Explicitly manual workflow with guarded inputs (`operation`, `confirm`).
- Allowed operations only:
  - relation repair apply;
  - label sync;
  - milestone normalization apply.
- Require explicit confirmation token before mutation step.

This wave is optional; local CLI invocation remains valid and preferred for minimal automation surface.

## Wave 4 — CLI-First Consolidation (deferred)

### W4-1: Reduce inline workflow logic

- Evaluate moving issue policy checks from inline `github-script` to `FlowOS.Tools.GitHub`.
- Keep workflows as thin runners/orchestrators.

### W4-2: Add workflow inventory audit command (optional)

- Consider `flowos-github workflow audit` for reproducible classification reports.
- Use only if it reduces drift and maintenance cost.

## Guardrails

- No workflow deletions without explicit review.
- No automatic mutation in scheduled workflows.
- No Project v2 mutation in unattended runs.
- Any new mutation path must be auditable and approval-gated.
