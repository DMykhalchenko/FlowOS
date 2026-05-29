# FlowOS GitHub Workflow

## GitHub Milestones

Use milestones as release containers aligned to roadmap:

- M0 Foundation
- M1 Core Domain Slice
- M2 Memberships
- M3 Payments
- M4 CRM
- M5 Website
- M6 Multi-Tenancy / SaaS Readiness
- M7 Automation
- M8 Commerce / Mini Shop
- M9 Gamification
- M10 Mobile / PWA

Each issue should be assigned to a milestone unless explicitly excluded.

## GitHub Issues

Issue hierarchy:
- Epic issue (`type:feature` + epic naming convention or dedicated epic template)
- Feature issue
- Task issue
- Bug issue

Rules:
- every feature/task links to parent epic
- every bug includes severity and reproducible steps
- tenant/security/audit impact must be stated for relevant issues

## GitHub Projects board

Project columns/status:
- Backlog
- Ready
- In Progress
- Review
- Done

Recommended board fields:
- Priority (`p1`, `p2`, `p3`)
- Area label
- Milestone
- Risk
- Size

## GitHub Releases

Create one release per completed milestone.

Release content:
- summary of delivered epics/features
- known limitations
- migration/deployment notes
- major fixes and security notes

## Labels

### Area labels
- `area:platform`
- `area:tenant`
- `area:crm`
- `area:scheduling`
- `area:booking`
- `area:attendance`
- `area:membership`
- `area:payments`
- `area:notifications`
- `area:automation`
- `area:shop`
- `area:gamification`
- `area:mobile`
- `area:infrastructure`
- `area:docs`

### Type labels
- `type:feature`
- `type:bug`
- `type:architecture`
- `type:documentation`
- `type:refactor`
- `type:test`
- `type:security`

### Priority labels
- `priority:p1`
- `priority:p2`
- `priority:p3`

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
- related issue links
- tenant/security/audit impact check
- tests run
- risks/rollout notes

PR should remain vertical and focused; avoid unrelated refactoring.

## Definition of Done

Use `docs/process/definition-of-done.md` as source of truth.

Additional workflow checks:
- milestone and labels set
- issue/epic linkage complete
- release notes input prepared for milestone closure
