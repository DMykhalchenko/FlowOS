# Issue Type Selection and Process Guard Compliance

## Purpose

Define how to choose `Epic` / `Feature` / `Task` / `Bug` issue types in FlowOS and ensure issue bodies satisfy the process guard.

## Process Guard Source

Canonical enforcement is in:
- `.github/workflows/issue-process-guard.yml`

When rules change there, this document and automation helpers must be updated in the same change.

## Classification Rules

### Epic

Use `Epic` for cross-issue business objectives that are delivered through child Features/Tasks.

Required body fields:
- `Trace Scope:`
- `Coverage Goal:`

### Feature

Use `Feature` for a deliverable product/platform increment with explicit behavior scope.

Required body fields:
- `Parent relation` or `Parent Epic link`
- `Trace IDs:`
- `Invariants Covered:`
- `Events Affected:`

### Task

Use `Task` for engineering/tooling/process implementation work with bounded technical scope.

Examples:
- CI and quality-gate hardening
- documentation/process automation
- helper scripts and safe workflow wrappers
- refactoring/supporting implementation needed by a Feature

Required body fields:
- `Parent issue link` (or `Parent relation`)
- `Trace IDs:`
- `Command/Query Scope:`

### Bug

Use `Bug` only for defects (unexpected incorrect behavior versus intended behavior).

Required body fields:
- `Severity` with `S1` / `S2` / `S3` / `S4` (or severity label)
- `Regression Test Needed`

## Task vs Bug Decision Guide

Choose `Task` when:
- work is planned engineering/process/tooling hardening;
- no user-visible incorrect behavior is being reported;
- objective is prevention, standardization, or governance.

Choose `Bug` when:
- behavior is wrong today and should be reproducible;
- there is user/system impact requiring severity triage;
- regression coverage decision is required.

CI/tooling classification:
- Failing CI caused by a real defect in code/config behavior: `Bug`.
- Planned CI/tooling improvements, guardrails, or workflow hardening: `Task`.

## Minimal Valid Body Examples

### Epic Example

```text
Trace Scope: TRC-001
Coverage Goal: Define milestone-level chain coverage for all child issues.
```

### Feature Example

```text
Parent relation: https://github.com/DMykhalchenko/FlowOS/issues/37
Trace IDs: TRC-001
Invariants Covered: INV-X-001
Events Affected: None
```

### Task Example

```text
Parent issue link: https://github.com/DMykhalchenko/FlowOS/issues/65
Trace IDs: TRC-TBD-PROCESS-GOVERNANCE
Command/Query Scope: N/A (process automation)
```

### Bug Example

```text
Severity: S2
Regression Test Needed: yes
```

## Common Process Guard Failures and Fixes

1. Missing `type:*` label
   - Fix: add one of `type:epic|type:feature|type:task|type:bug`.
2. Missing `priority:*` label
   - Fix: add one of `priority:P0|P1|P2|P3`.
3. Missing milestone
   - Fix: assign milestone or include explicit `no-milestone` justification.
4. Task created without `Parent issue link` / `Trace IDs:` / `Command/Query Scope:`
   - Fix: add exact required headings.
5. Bug created as task-like process work
   - Fix: convert to `Task` and provide Task-required metadata.
6. Feature/Task parent expressed only in text, no GitHub relation
   - Fix: set first-class sub-issue relation in GitHub; keep body link as mirror.

## Automation Guidance

Use repository scripts instead of ad-hoc text:
- `scripts/github/New-IssueBody.ps1`
- `scripts/github/Test-IssueReadiness.ps1 -Preset ProcessGuardParity`

These helpers reduce process-guard failures before push/PR.
