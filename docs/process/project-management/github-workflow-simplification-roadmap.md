# GitHub Workflow Simplification Roadmap

**Date:** 2026-06-01  
**Related:** #183, #182, #181, #180, #220  
**Based on:** `github-workflow-policy-audit.md`

## Operating Model

```text
GitHub Project fields  -> planning metadata source of truth
GitHub native relations -> hierarchy source of truth
Issue body             -> business context and acceptance evidence
PR body                -> change explanation and verification evidence
flowos-github          -> report / audit / approved apply mechanism
GitHub Actions         -> minimal blocking quality gates + report publication
```

- Scheduled workflows: report-only.
- Blocking workflows: build/test/security/runtime guardrails only.
- Mutation workflows: manual only (`workflow_dispatch` or local CLI with explicit apply confirmation).

## Source-of-Truth Matrix

| Field | Canonical Source | Validated By | Blocking? |
| --- | --- | --- | --- |
| Issue type, priority labels | GitHub labels (native) | `issue-process.yml` | Advisory (comment only) |
| Bug severity label | GitHub labels (native) | `issue-process.yml` | Advisory (comment only) |
| Milestone | GitHub milestone (native) | `flowos-governance-audit.yml` (report) | No — report-only |
| Project assignment / status | GitHub Project v2 fields | `flowos-governance-audit.yml` (report) | No — report-only |
| Parent/sub-issue hierarchy | GitHub native sub-issues | `flowos-governance-audit.yml` (report) | No — report-only |
| Epic/Feature/Task body content (Trace IDs, Parent relation, etc.) | Issue body | `issue-process.yml` | Advisory (comment only) |
| Bug body content (Regression Test Needed) | Issue body | `issue-process.yml` | Advisory (comment only) |
| PR summary / scope / validation | PR body | `pr-ci.yml` | Blocking |
| PR linked issue reference | PR body | `pr-ci.yml` | Blocking |
| Build / tests / format | Source | `pr-ci.yml` | Blocking |
| Container smoke | Runtime | `podman-smoke.yml` | Blocking |
| Governance completeness report | All sources | `flowos-governance-audit.yml` | Report-only |

**Principle:** Body fields are checked only for genuine content evidence (context, acceptance criteria, trace IDs). They are never treated as canonical mirrors of GitHub Project fields, milestones, or native relations.

## Current Workflow Set

| Workflow | Role | Policy Class |
| --- | --- | --- |
| `pr-ci.yml` | PR contract + build/test/format + coverage artifacts | BLOCKING |
| `podman-smoke.yml` | Container/runtime smoke gate | BLOCKING |
| `flowos-governance-audit.yml` | Scheduled governance reporting | REPORT-ONLY |
| `issue-process.yml` | Issue validation + advisory feedback | ADVISORY (comment + label, no job failure) |

## Check Classification

### Blocking checks (fail the PR/build)

- `pr-ci.yml`: required PR body sections present (Summary, Related Issues, Scope, Validation, Traceability with Trace IDs, linked issue reference).
- `pr-ci.yml`: build, tests, format.
- `podman-smoke.yml`: container smoke.

### Advisory checks (comment + label, no job failure)

- `issue-process.yml`: `type:*` and `priority:*` labels present.
- `issue-process.yml`: bug `severity:S*` label present.
- `issue-process.yml`: body content for traceability fields (Trace IDs, Parent relation, Command/Query Scope, etc.).

### Report-only checks (scheduled, artifact output only)

- `flowos-governance-audit.yml`: milestone assignment, Project field completeness, relation coverage, label coverage, overall governance score.

## Deprecated Requirements

The following body-mirror patterns are **deprecated** and must not be required in PR or issue bodies:

| Pattern | Was Required In | Now Handled By |
| --- | --- | --- |
| `### Project` section in PR body | PR template | GitHub Project v2 fields |
| Milestone in PR body | PR template | GitHub milestone (native) + governance audit |
| Label list in PR body | PR template | GitHub labels (native) + governance audit |
| Development links in PR body | PR template | GitHub development links (native) |
| Relation verification in PR body | PR template | GitHub sub-issues / relations (native) |
| Milestone required in issue-process.yml | `issue-process.yml` | Governance audit report |

## Wave 1 — Policy Alignment ✅ (completed via #183, #216–#218)

- Canonical workflow classes recorded.
- Stale workflow references removed.
- Scheduled audit preserved as report-only.
- `pr-ci.yml` and `podman-smoke.yml` kept as blocking gates.

## Wave 2 — Source-of-Truth Normalization (this task, #220)

### W2-1: Roadmap — source-of-truth matrix ✅

Added above. Distinguishes blocking, advisory, and report-only tiers. Removes body-mirror requirements.

### W2-2: `issue-process.yml` — advisory-only mode

- Remove `core.setFailed` call; replace with advisory comment + label only.
- Remove `milestone` from required fields (planning source of truth is GitHub Project).
- Keep `type:*` / `priority:*` label checks and type-specific body content checks.
- `status:needs-info` label added only when genuine content fields are missing; cleared when complete.

### W2-3: PR template — simplified to review evidence

- Remove `## GitHub Metadata` section.
- Remove `## FlowOS Automation Evidence` section.
- Remove `## Documentation Updates` section.
- Rename `## Testing` → `## Validation`.
- Simplify `## Traceability` to Trace IDs only.
- Keep `## Summary`, `## Related Issues`, `## Scope / Impact`, `## Validation`, `## Traceability`, `## Notes`.

### W2-4: `pr-ci.yml` validate step — align required snippets

- Update required snippet list to match simplified PR template.

## Wave 3 — Manual apply workflow entry point (optional, deferred)

### W3-1: Add `workflow_dispatch`-only governance apply workflow

- Explicitly manual workflow with guarded inputs (`operation`, `confirm`).
- Allowed operations only: relation repair apply; label sync; milestone normalization apply.
- Require explicit confirmation token before mutation step.

This wave remains optional; local CLI invocation is preferred.

## Wave 4 — CLI-First Consolidation (deferred)

### W4-1: Reduce inline workflow logic

- Evaluate moving issue policy checks from inline `github-script` to `FlowOS.Tools.GitHub`.
- Keep workflows as thin runners/orchestrators.

### W4-2: Add workflow inventory audit command (optional)

- Consider `flowos-github workflow audit` for reproducible classification reports.

## Guardrails

- No workflow deletions without explicit review.
- No automatic mutation in scheduled workflows.
- No Project v2 mutation in unattended runs.
- Any new mutation path must be auditable and approval-gated.
- Body fields are evidence, not canonical metadata mirrors.
