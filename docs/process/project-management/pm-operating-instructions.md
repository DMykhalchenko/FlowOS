# PM Operating Instructions

## Purpose

Define mandatory GitHub PM checks and execution modes that Agents must follow before any non-trivial implementation work.

Issue type selection guidance reference:
- `docs/process/project-management/issue-type-selection-guidelines.md`

## When Agents Must Use This Instruction

Use this instruction for any non-trivial work that changes product behavior, architecture, contracts, tests, delivery flow, or module interactions.

## Tool-First PM Rule

Agents must use `FlowOS.Tools.GitHub` before making PM readiness, planning, or implementation-blocker conclusions.

Rules:
- do not rely only on natural-language interpretation of issue bodies when a CLI command exists
- run the mapped command for the current lifecycle/PM action before concluding readiness
- use PowerShell scripts in `scripts/github` only when they are documented thin launchers or when the required CLI command is explicitly marked as future work
- for M0 fallback cases, script warnings do not automatically block implementation unless hard blockers are reported

If a command cannot run due to environment, auth, network, or plugin limitation, Agents must:
- state the failed command
- state the failure reason
- use the fallback path from `docs/process/tooling-limitations.md`
- mark the result as `Manual Verification Required` instead of claiming automation success

Required command mapping:
- Start implementation work: `flowos issue start <issue>` (idempotent branch setup + work context written to daemon)
- Finish implementation and open PR: `flowos issue finish <issue>` (pushes branch, opens PR via `flowos pr open`)
- Audit issue governance: `flowos audit <issue>`
- Pre-planning scan (drift, metrics): `flowos preplan`
- Sync GitHub backlog: `flowos sync`
- PR validation: `flowos pr validate <pr>`
- Issue readiness: `flowos issue validate <issue>`
- Current GitHub state snapshot (legacy planning): `flowos-github state export`
- Backlog/governance overview (legacy): `flowos-github backlog normalize`
- Drift detection (legacy): `flowos-github drift detect`
- Issue normalization preview (legacy): `flowos-github issue normalize --issue <issue> --dry-run`
- Relation repair preview (legacy): `flowos-github relation repair`
- Project sync preview (legacy): `flowos-github project sync --dry-run`
- PR evidence (legacy): `flowos-github pr evidence --pr <pr> --out <path>`
- Bulk metadata sync (legacy): `flowos-github backlog sync`

Fallbacks (use only when `flowos` daemon is unavailable):
- `flowos-github work start --issue <issue>` — branch setup + work context artifact
- `flowos-github work finish --issue <issue>` — PR creation with git state validation
- Mark any fallback output as `Manual Verification Required`.

PR creation and automation conventions:
- Never call `gh pr create` directly; always use `flowos issue finish` / `flowos pr open`.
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

For M0 quality-gate tasks under `#37`, Agents may proceed when all conditions below are true:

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

## Required Output Format for Agents When Blocked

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
