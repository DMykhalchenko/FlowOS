# Issue Traceability Rules

## Purpose

Operationalize traceability from `docs/domain/traceability-matrix.md` in day-to-day GitHub workflow.

## Core Rule

Every non-trivial Feature/Task/Bug must reference at least one `Trace ID`.

Format:
- `Trace IDs: TRC-00X, TRC-00Y`

## Where to Add Trace IDs

- Epic issue: list expected Trace IDs covered by child issues.
- Feature issue: required field in description.
- Task issue: required field in description.
- Bug issue: required when bug maps to existing workflow trace.
- Pull Request: include implemented/fixed Trace IDs.

## Mandatory Fields by Issue Type

### Epic
- `Trace Scope:` list relevant Trace IDs.
- `Coverage Goal:` what business chain is expected to be covered.

### Feature
- `Trace IDs:` required
- `Invariants Covered:` invariant IDs from `docs/domain/invariants.md`
- `Events Affected:` from `docs/domain/events.md`

### Task
- `Trace IDs:` required
- `Command/Query Scope:` from `docs/domain/commands-and-queries.md`

### Bug
- `Trace IDs:` required if mapped
- `Broken Invariant:` invariant ID (if known)
- `Regression Test Needed:` yes/no

## PR Traceability Requirements

Each PR must include section:

```text
Traceability
- Trace IDs:
- Invariants:
- Events:
- Tests added/updated:
```

PR cannot be considered complete if trace linkage is missing for non-trivial changes.

## Labeling Guidance

Use labels together with Trace IDs:
- `type:*`
- `domain:*`
- `priority:*`
- `tenant`/`security`/`audit` when relevant

Trace IDs do not replace labels; both are required for governance.

## Review Checklist

Reviewers verify:
- trace IDs are valid and exist
- linked invariants match described behavior
- test plan aligns with trace coverage
- changed events/contracts are reflected in domain docs

## Milestone and Release Use

Before milestone closure:
- check all planned Trace IDs are covered by closed issues
- unresolved Trace IDs move explicitly to next milestone

Before release:
- verify critical Trace IDs for that milestone have passing tests

## Change Management

When domain docs change:
- update trace matrix first
- then update linked issues/epics if trace IDs changed
- note trace change in PR summary

## Exception Handling

Allowed only for:
- trivial typo/docs-only updates
- pure formatting changes

Even then, PR should state:
- `Traceability: Not applicable (docs/formatting only)`

## Quick Templates

### Feature/Task Description Snippet

```text
Trace IDs: TRC-00X
Invariants Covered: INV-...
Events Affected: EventA, EventB
Test Focus: ...
```

### PR Snippet

```text
Traceability
- Trace IDs: TRC-00X
- Invariants: INV-...
- Events: EventA
- Tests added/updated: ...
```
