<!-- STATUS: ARCHIVED — early M0-M4 GitHub workflow notes. Superseded by docs/process/developer-workflow.md and docs/process/project-management/. -->

# FlowOS GitHub Workflow

## GitHub Milestones

Use milestones as release containers aligned to roadmap:

- M0 - Foundation & Pre-MVP Setup
- M1 - Core Operations MVP
- M2 - Payments & Memberships
- M3 - Engagement, Shop, Analytics
- M4 - SaaS Hardening

Each issue should be assigned to a milestone unless explicitly excluded.

## GitHub Issues

Issue hierarchy:
- Epic issue (`type:epic` + epic naming convention or dedicated epic template)
- Feature issue
- Task issue
- Bug issue

Rules:
- every feature/task links to parent epic
- every bug includes severity and reproducible steps
- tenant/security/audit impact must be stated for relevant issues
- issue-type selection must follow `docs/process/project-management/issue-type-selection-guidelines.md`

## GitHub Projects board

Project columns/status:
- Backlog
- Ready
- In Progress
- In Review
- Blocked
- Done

Recommended board fields:
- Priority (`P0`, `P1`, `P2`, `P3`)
- Domain
- Target Milestone
- Risk (`Low`, `Medium`, `High`)
- Size (`XS`, `S`, `M`, `L`, `XL`)

## GitHub Releases

Create one release per completed milestone.

Release content:
- summary of delivered epics/features
- known limitations
- migration/deployment notes
- major fixes and security notes

## Labels

### Domain labels
- `domain:platform`
- `domain:crm`
- `domain:scheduling`
- `domain:booking`
- `domain:attendance`
- `domain:memberships`
- `domain:payments`
- `domain:notifications`
- `domain:gamification`
- `domain:shop`
- `domain:analytics`
- `domain:auth`
- `domain:ui`
- `domain:integrations`

### Type labels
- `type:epic`
- `type:feature`
- `type:task`
- `type:bug`
- `type:chore`

### Priority labels
- `priority:P0`
- `priority:P1`
- `priority:P2`
- `priority:P3`

## Issue templates

Use templates in `.github/ISSUE_TEMPLATE`:
- epic
- feature
- task
- bug

All templates should enforce clear acceptance criteria and linkage to milestone/epic context.

## Pull request expectations

Each PR should include:
- purpose and scope
- related issue links with explicit reference syntax (`Closes #...` and/or `Related: #...`)
- tenant/security/audit impact check
- tests run
- risks/rollout notes

PR body format is mandatory:
- use the exact headings in `.github/pull_request_template.md`
- include `## Related Issues`, `## Scope / Impact`, `## Validation`, and `## Traceability`
- in `## Scope / Impact` and `## Notes`, document relevant project, labels, milestone, and development-link checks when automation cannot verify them
- in `## Traceability`, include `Trace IDs:`, `Invariants:`, `Events:`, and `Tests added/updated:`

PR should remain vertical and focused; avoid unrelated refactoring.

## Definition of Done

Use `docs/process/definition-of-done.md` as source of truth.

Additional workflow checks:
- milestone and labels set
- issue/epic linkage complete
- release notes input prepared for milestone closure
