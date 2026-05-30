# Codex PM Operating Instructions

## Purpose

Define mandatory GitHub PM checks and execution modes that Codex must follow before any non-trivial implementation work.

## When Codex Must Use This Instruction

Use this instruction for any non-trivial work that changes product behavior, architecture, contracts, tests, delivery flow, or module interactions.

## Pre-Implementation Checklist

Before coding, verify all items:

- [ ] Issue exists
- [ ] Correct Project
- [ ] Milestone
- [ ] Iteration
- [ ] Status
- [ ] Readiness
- [ ] Parent relation
- [ ] Dependencies reviewed
- [ ] Trace IDs
- [ ] Acceptance criteria
- [ ] Test expectations
- [ ] Tenant/security/privacy impact
- [ ] Documentation impact

If any checkbox fails, implementation is blocked until corrected or explicitly waived by owner decision.

## Planning-Only Mode

Use Planning-Only mode when PM metadata is incomplete, work is still being decomposed, or readiness is not met.

Rules:
- do not change product code
- report exact PM gaps
- propose minimal corrections needed to become Ready
- confirm whether work is blocked

## Implementation Mode

Use Implementation mode only when checklist is fully satisfied and issue is in active execution (`Ready` or `In Progress`) with `Readiness = Ready` and assigned `Iteration`.

Rules:
- keep changes inside module/tenant/security boundaries
- keep traceability, tests, and documentation aligned
- do not bypass missing PM metadata

## PR Preparation Mode

Before PR creation/merge:
- ensure PR closes exact implementation issue(s)
- do not close parent epic unless all required children are complete
- verify linked issue still has valid milestone, iteration, status, readiness, and trace IDs
- include test evidence and documentation impact summary

## What To Do When GitHub Project Data Is Unavailable

When project field data cannot be read due to tooling/network/runtime limitations:
- do not assume readiness
- switch to Planning-Only mode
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
