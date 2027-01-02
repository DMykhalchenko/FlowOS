# GitHub Projects Governance

## Purpose

Define enforceable governance for using GitHub Projects as FlowOS execution control.

## Core Governance Rules

- GitHub Projects are authoritative execution views.
- Issues alone are not enough.
- Labels alone are not enough.
- Milestones answer "which release".
- Start date and Close date answer "when it was worked on"; the release history (`release-windows.md`, `flowos release history`) answers "when it shipped". There are no sprints.
- Readiness answers "is it prepared".
- Status answers "where it is in execution".
- Relations answer "how work is structured".
- Dependencies answer "what blocks what".

## Required Project Fields

Every active implementation issue in Project scope must carry:

- Project
- Status
- Priority
- Size
- Domain
- Target Milestone
- Work Type
- Trace IDs
- Readiness
- Owner Role

Recommended lifecycle values:

- Status: `Backlog`, `Ready`, `In Progress`, `In Review`, `Blocked`, `Done`
- Readiness: `Needs Refinement`, `Design Needed`, `Design Ready`, `Ready`, `Blocked`
- Work Type: `Discovery`, `Design`, `Implementation`, `Testing`, `Documentation`, `Process/Automation`

## Fields the Daemon Writes (flowos-ops#2914)

These fields carry the data for planning and for statistics (cycle time, throughput by Size). The `flowos-ops` daemon writes them; nobody types them.

| Field | Type | Written | From |
|---|---|---|---|
| Start date | date | at `flowos issue start`, **once** (a restart keeps the first day) | the day of the claim |
| Close date | date | when the daemon announces the issue closed | the day GitHub closed the issue (a merge, a person or the daemon alike) |
| Size | select | at create (`--size`, or a `size:*` label) | the plan; an issue without one is listed by `flowos project lint` |
| Readiness | select | follows Status through start, PR open, review, merge and reopen | never frozen at its creation value |
| Hours to PR | number | when the daemon announces the issue closed | first `issue.started` → first PR opened |
| Hours in review | number | when the daemon announces the issue closed | first PR opened → the close (all layers of a stack sit inside it) |

The two number fields are created by the daemon the first time it has a value for them; a missing event leaves its number out and is never guessed. The Development panel of the issue is filled by creating the branch as the issue's linked branch when `issue start` / `issue next-layer` cut it (`flowos-ops` `docs/runbooks/stacked-prs.md` → *The Development link of the issue* for what GitHub allows).

**Removed fields (owner, 2026-11-20): Quarter, Iteration and Risk.** Risk was derived from Priority and carried nothing of its own; Quarter and Iteration solved a capacity problem this team does not have. The daemon tolerates a board without them (it logs a missing field once per run), and `flowos project audit` does not look for them.

## Keeping the Board Honest

- `flowos project audit` — read-only. Lists single-select options that differ only in case or still carry the default grey, and, per field, the open issues whose board value contradicts their labels or is blank (the same comparison the sync writes from). Limits: it reads the first 50 fields of the board without paging, and `GRAY` is also a colour someone may choose on purpose, so a deliberately grey option stays a finding until an allow-list exists — decide that before a CI check depends on its exit code.
- `flowos project backfill` — fills Start date, Close date, Hours to PR and Hours in review of issues closed before the daemon wrote them, from the daemon's events and GitHub's PR open time. Dry-run unless `--apply`; only a **blank** field is written; an issue that is not on the board is counted and not added; `--budget` bounds one run and the next run continues. A Start date taken from the day the first PR opened (no claim was logged) is counted apart: it is later than the real start.
- **Not done by tooling yet:** deduplicating the options of Status, Readiness, Work Type, Team, Domain, Owner Role and Priority and giving each a colour. `updateProjectV2Field` takes the whole option list and may clear the values of the items that held the old options, so it waits for a proof on a scratch project and the owner's decision after it; until then the audit's list is the work list.

## Minimum Execution Policy

- Non-trivial implementation starts only when required fields and relations are complete.
- Feature/Task hierarchy must use GitHub Relations/Sub-issues as canonical source.
- Dependency state must be represented with GitHub dependency relations, not only text.
- Missing required field(s) move issue to planning correction, not implementation.

## Relation and Dependency Governance

- Parent relation is required for Feature and Task issues.
- Dependency review is mandatory before moving to In Progress.
- Blocked issues must include explicit unblock condition and owner.
- Relations/Sub-issues are canonical hierarchy.
- Issue body links are mirrors only.
- If relation mutation is blocked by tooling, automation must report `Manual Verification Required`.

## Milestone and Readiness Semantics

- Milestone selects the release bucket.
- A release promotes `main` on any day (`release-windows.md`); there is no iteration field.
- Readiness confirms planning completeness.
- Status reflects current execution state.

## PR Governance Link

- PR must close exact implementation issue(s).
- Parent epic is closed only when all required child issues are complete.
- An epic untouched for weeks is reviewed **one by one, never in bulk** (owner, 2026-10-19 15:10, DEC-368): all
  children closed → close it; open children but none in work → `status:deferred` with a comment; the parent of
  active work → keep it. The result is a table.
- A status summary is over the **whole repo**, not only the children of epics, and contains nothing "from
  memory": no measurement, no line (owner, 2026-10-19 10:40).

## References

- `docs/process/project-management/pm-operating-instructions.md`
- `docs/process/project-management/github-project-management.md`
- `docs/process/project-management/project-health-dashboard.md`
