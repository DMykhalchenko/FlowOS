# Issue Traceability Rules

## Purpose

Operationalize traceability from `docs/domain/traceability-matrix.md` in day-to-day GitHub workflow.

## Core Rule

Every non-trivial Feature/Task/Bug must reference at least one `Trace ID`.

Examples:
- `Trace IDs: TRC-001, TRC-005`
- `Trace IDs: TRC-INT-001`
- `Trace IDs: TRC-GOV-001`

Trace IDs are stable delivery references. They connect GitHub work, domain documentation, implementation changes, tests, and release review. They are not labels, issue numbers, milestone names, correlation IDs, or runtime telemetry identifiers.

## Trace ID Strategy

### Canonical ID families

Use the narrowest existing family that matches the artifact being traced:

| Family | Format | Owner | Use |
| --- | --- | --- | --- |
| Domain workflow | `TRC-001` | `docs/domain/traceability-matrix.md` | Core business workflows and release-critical vertical slices. |
| Domain sub-family | `TRC-INT-001` | `docs/domain/traceability-matrix.md` | Domain workflow groups that need a named prefix, such as Integrations. |
| Architecture/process/product/UI | `TRC-<SCOPE>-001` | Owning documentation area | Non-domain governance, architecture, product, or UI traceability where no domain workflow row exists. |
| Legacy alias | `FLOWOS-*` | Owning documentation area | Existing legacy references only. Do not create new `FLOWOS-*` Trace IDs. |
| Placeholder | `TRC-TBD-<SCOPE>` | Planning only | Temporary backlog intake when the real trace row is not decided yet. Must be resolved before release readiness. |

New domain workflow Trace IDs must be added to `docs/domain/traceability-matrix.md` before implementation work depends on them. New non-domain Trace IDs must be declared near the owning source-of-truth document and should use a scope prefix such as `TRC-UX-*`, `TRC-UI-*`, `TRC-GOV-*`, `TRC-ARCH-*`, or `TRC-SEC-*`.

### Format rules

1. Trace IDs use uppercase ASCII letters, digits, and hyphens.
2. Numeric domain IDs use three digits: `TRC-001`, `TRC-014`.
3. Scoped IDs use an uppercase scope and three-digit suffix: `TRC-GOV-001`, `TRC-UI-BLUEPRINT-001`.
4. A single issue or PR may list multiple IDs separated by commas.
5. Do not encode issue numbers, PR numbers, assignees, dates, or milestones in a Trace ID.
6. Do not rename or reuse an existing Trace ID for a different workflow. If scope changes materially, add a new ID and mark the old mapping as superseded in the owning document.

### Placeholder policy

`TRC-TBD-*` placeholders are allowed only to prevent early backlog intake from blocking when the trace row is not yet decided. They carry planning intent, not release-grade traceability.

Rules:

1. Placeholders may appear on backlog issues, draft planning documents, and early governance tasks.
2. Placeholders must not be treated as covered release traceability.
3. A PR may include a placeholder only when the PR explicitly resolves traceability policy or documentation and states the remaining replacement work.
4. Feature and product implementation PRs must use real Trace IDs before merge unless the owner explicitly accepts `Manual Verification Required`.
5. Project field automation must not auto-apply placeholder-only Trace IDs as final Project metadata.

## Trace Graph Model

The trace graph is a directed evidence graph, not a separate database. Its canonical nodes are the existing repository and GitHub artifacts.

### Nodes

| Node | Source |
| --- | --- |
| Trace ID | `docs/domain/traceability-matrix.md` or owning non-domain document |
| Workflow | `docs/domain/workflows.md`, `docs/domain/traceability-matrix.md`, scoped product/process docs |
| Invariant | `docs/domain/invariants.md` |
| Command / Query | `docs/domain/commands-and-queries.md` |
| Event | `docs/domain/events.md` |
| Test evidence | test files, PR validation output, CI artifacts |
| Issue | GitHub issue body, labels, milestone, Project fields |
| Pull request | PR body, linked issue, validation evidence |
| Milestone / release | GitHub milestone and release-readiness report |
| Documentation artifact | source-of-truth doc that owns the rule, workflow, or policy |

### Edges

| Edge | Meaning |
| --- | --- |
| `Trace ID -> Workflow` | The trace row describes a business/process workflow. |
| `Workflow -> Invariant` | The workflow is governed by the invariant. |
| `Workflow -> Command/Query` | The workflow is executed or observed through the command/query. |
| `Command/Query -> Event` | State change emits or reacts to the event. |
| `Trace ID -> Issue` | The issue plans work for the trace row. |
| `Issue -> Pull Request` | The PR implements, documents, or validates the issue. |
| `Pull Request -> Test evidence` | The PR adds/updates or explicitly justifies tests. |
| `Trace ID -> Milestone` | The trace row is planned for release closure in the milestone. |
| `Trace ID -> Documentation artifact` | The trace row is defined or governed by the document. |

### Graph ownership

The graph is reconstructed from source files and GitHub metadata:

1. `docs/domain/traceability-matrix.md` is canonical for domain workflow trace rows.
2. Owning non-domain documents are canonical for scoped process, product, UI, architecture, and security trace rows.
3. GitHub issues and PRs are evidence that work claims or completes trace coverage.
4. Project fields are operational projections. They help query the graph but do not replace source documents or issue/PR traceability sections.

## Traceability Coverage Rules

Coverage means every required graph edge for the relevant work type has concrete evidence.

### Required evidence by work type

| Work type | Required coverage |
| --- | --- |
| Epic | Trace scope, coverage goal, child issues mapped to Trace IDs. |
| Feature | Trace IDs, invariants covered, events affected, acceptance criteria, test plan. |
| Task | Trace IDs, command/query scope, definition of done, parent relation. |
| Bug | Trace IDs when mapped, broken invariant when known, regression test decision. |
| PR | Trace IDs, invariants, events, tests added/updated or reason not run. |

### Coverage states

| State | Meaning |
| --- | --- |
| Planned | Trace ID is referenced by an open issue or planned milestone. |
| Implemented | Linked PR merged with matching traceability section. |
| Tested | Linked PR or CI evidence includes relevant tests or an explicit accepted test rationale. |
| Released | Milestone/release review confirms required Trace IDs are implemented and tested. |
| Deferred | Trace ID explicitly moved to a later milestone with rationale. |

### Minimum coverage checks

Before implementation:
- linked issue has real Trace IDs or an explicit placeholder rationale;
- parent relation is present;
- required invariants/events/command-query sections are present for the issue type.

Before PR merge:
- PR closes or relates to the exact implementation issue;
- PR traceability matches the linked issue;
- tests or no-test rationale cover the Trace IDs;
- changed commands, events, invariants, or policies are reflected in the owning docs.

Before milestone closure:
- every required Trace ID for the milestone is `Implemented` or explicitly `Deferred`;
- critical Trace IDs are `Tested`;
- placeholder-only Trace IDs are not counted as released coverage.

## Release Traceability Requirements

Release readiness must report trace coverage by milestone.

Minimum release review output:

1. Trace IDs planned for the milestone.
2. Linked issues and PRs for each Trace ID.
3. Coverage state: `Planned`, `Implemented`, `Tested`, `Released`, or `Deferred`.
4. Missing required edges: issue, PR, command/query, event, invariant, test, or doc evidence.
5. Placeholder IDs requiring replacement.
6. Owner decision for each deferred or manually verified item.

Release cannot be considered trace-complete when:

- a required milestone Trace ID has no linked issue or PR evidence;
- a product implementation Trace ID has no test evidence or accepted no-test rationale;
- a `TRC-TBD-*` placeholder is the only trace reference for a release-critical item;
- changed domain commands, events, or invariants are not reflected in the source-of-truth docs.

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
Trace IDs: TRC-001
Invariants Covered: INV-...
Events Affected: EventA, EventB
Test Focus: ...
```

### PR Snippet

```text
Traceability
- Trace IDs: TRC-001
- Invariants: INV-...
- Events: EventA
- Tests added/updated: ...
```
