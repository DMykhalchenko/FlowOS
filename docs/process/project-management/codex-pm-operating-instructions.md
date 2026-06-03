# Codex PM Operating Instructions

## Purpose

Define mandatory GitHub PM checks and execution modes that Codex must follow before any non-trivial implementation work.

Issue type selection guidance reference:
- `docs/process/project-management/issue-type-selection-guidelines.md`

## When Codex Must Use This Instruction

Use this instruction for any non-trivial work that changes product behavior, architecture, contracts, tests, delivery flow, or module interactions.

## Tool-First PM Rule

Codex must use `FlowOS.Tools.GitHub` before making PM readiness, planning, or implementation-blocker conclusions.

Rules:
- do not rely only on natural-language interpretation of issue bodies when a CLI command exists
- run the mapped command for the current lifecycle/PM action before concluding readiness
- use PowerShell scripts in `scripts/github` only when they are documented thin launchers or when the required CLI command is explicitly marked as future work
- for M0 fallback cases, script warnings do not automatically block implementation unless hard blockers are reported

If a command cannot run due to environment, auth, network, or plugin limitation, Codex must:
- state the failed command
- state the failure reason
- use the fallback path from `docs/process/tooling-limitations.md`
- mark the result as `Manual Verification Required` instead of claiming automation success

Required command mapping:
- Start implementation work: `flowos-github work start --issue <issue>` (idempotent branch setup + work context artifact)
- Finish implementation and open PR: `flowos-github work finish --issue <issue>` (canonical path — validates git state, pushes, opens PR)
- Current GitHub state snapshot: `flowos-github state export`
- Backlog/governance overview: `flowos-github backlog normalize`
- Drift detection: `flowos-github drift detect`
- Drift classification: `flowos-github drift plan`
- Issue readiness: `flowos-github issue audit --issue <issue>`
- Issue normalization preview: `flowos-github issue normalize --issue <issue> --dry-run`
- Relation verification or repair preview: `flowos-github relation repair`
- Parent mirror check for one pair: `flowos-github relation ensure --parent <parent> --child <child> --dry-run`
- Project sync preview: `flowos-github project sync --dry-run`
- PR validation: `flowos-github pr validate --pr <pr>`
- PR evidence: `flowos-github pr evidence --pr <pr> --out <path>`
- Bulk metadata sync preview: `flowos-github backlog sync --dry-run` (review before applying)
- Bulk metadata sync apply: `flowos-github backlog sync` (triggered by the scheduled `metadata-sync.yml` workflow; `workflow_dispatch` remains available for immediate repair)

Fallbacks (use only when lifecycle commands cannot run):
- `flowos-github dev start --issue <issue>` — branch setup without work context artifact
- `flowos-github pr open --issue <issue>` — PR creation without git state validation
- Mark any fallback output as `Manual Verification Required`.

PR creation and automation conventions:
- Never call `gh pr create` directly; always use `flowos-github work finish` or `flowos-github pr open`.
- Branch naming, duplicate prevention, and body generation are enforced by the CLI.
- Full rules: `docs/process/project-management/github-pr-automation.md`.

Temporary gaps still tracked in `docs/process/project-management/github-script-migration.md`:
- Planning reports: future `flowos-github report planning`; use the documented existing script only when the report is required and record `Manual Verification Required` if it cannot run.
- Phase-specific readiness: future `flowos-github issue audit --phase`; use `flowos-github issue audit --issue <issue>` plus the linked issue/body/template review today.
- Issue body generation: future `flowos-github issue body`; use `.github/ISSUE_TEMPLATE/*.yml` directly today.
- Iteration candidate activation: future `flowos-github issue normalize --preset IterationCandidate`; do not mutate iteration/project fields without explicit owner confirmation.

## Pre-Implementation Checks

Before coding, evaluate checks as hard blockers vs soft warnings.

### Hard Blockers

Implementation is blocked unless corrected or explicitly waived by owner decision:

- issue does not exist
- missing milestone and no explicit `no-milestone` justification
- missing parent/sub-issue relation for `Feature`/`Task`
- missing Trace IDs and no explicit `N/A`
- missing acceptance criteria
- missing test expectations
- `Status` is not `Ready` or `In Progress` (unless owner explicitly authorizes a planning-to-execution transition)
- issue type/body metadata does not satisfy `.github/workflows/issue-process-guard.yml`

### Soft Warnings

Report as warnings; do not auto-block implementation when hard blockers are satisfied:

- missing assignee
- missing explicit `Readiness` when readiness can be inferred from complete issue body and labels
- missing explicit `Iteration` for documented M0 quality-gate tasks under `#37`
- GitHub Project field unavailable due to tooling/network/runtime limitation

## Planning-Only Mode

Use Planning-Only mode when hard blockers are present, PM metadata is incomplete for safe execution, or work is still being decomposed.

Rules:
- do not change product code
- report exact PM gaps
- propose minimal corrections needed to become Ready
- confirm whether work is blocked

## Implementation Mode

Use Implementation mode when hard blockers are satisfied and the issue is in active execution (`Ready` or `In Progress`) unless an owner-approved transition exception applies.

Rules:
- keep changes inside module/tenant/security boundaries
- keep traceability, tests, and documentation aligned
- do not bypass hard blockers
- report soft warnings in implementation notes

## Execution Fallback for M0 Quality-Gate Tasks

For M0 quality-gate tasks under `#37`, Codex may proceed when all conditions below are true:

- issue is in the documented M0 quality-gate plan
- parent issue is known
- milestone exists
- traceability exists
- acceptance criteria and test expectations exist
- owner explicitly requested implementation

When this fallback is used, unresolved Project-field gaps are warnings, not blockers, and must be reported explicitly.

## PR Preparation Mode

Before PR creation/merge:
- ensure PR closes exact implementation issue(s)
- do not close parent epic unless all required children are complete
- verify linked issue still has valid milestone, iteration, status, readiness, and trace IDs
- include test evidence and documentation impact summary

## What To Do When GitHub Project Data Is Unavailable

When project field data cannot be read due to tooling/network/runtime limitations:
- do not invent or fabricate metadata values
- apply the M0 quality-gate fallback when eligible
- treat unresolved project-field gaps as soft warnings when fallback applies
- otherwise switch to Planning-Only mode
- report missing verifications and why they matter
- provide manual GitHub checks required to unblock
- reference `docs/process/tooling-limitations.md`

## Required Output Format for Codex When Blocked

When any required field is missing or unverifiable, output:

- Missing field: `<field>`
- Why it matters: `<impact on readiness/traceability/delivery safety>`
- Recommended correction: `<exact metadata or relation to set>`
- Implementation blocked: `Yes/No`

### Blocked Output Example

```text
Missing field: Iteration
Why it matters: Active implementation without iteration breaks delivery scheduling and sprint-level traceability.
Recommended correction: Assign the issue to the current 2-week iteration in the owning GitHub Project.
Implementation blocked: Yes
```
