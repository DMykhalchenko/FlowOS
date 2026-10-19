# FlowOS Collaboration Workflow

## Purpose

Define how collaborators move work from planning to delivery in GitHub with predictable ownership and minimal ambiguity.

## Source Alignment

- `docs/process/project-management/github-project-management.md`
- `docs/process/project-management/pm-operating-instructions.md`
- `docs/process/project-management/github-projects-governance.md`
- `docs/process/project-management/project-health-dashboard.md`
- `docs/process/project-management/issue-traceability-rules.md`
- `docs/process/definition-of-done.md`
- `docs/process/change-rules.md`
- `docs/process/tooling-limitations.md`

## Roles and Ownership

- Product/Architecture Owner:
  - validates scope and architecture boundaries
  - approves milestone and epic intent
- Delivery Owner:
  - drives issue progression across project statuses
  - ensures DoR/DoD checks are completed
- Implementer:
  - executes tasks/features inside module boundaries
  - updates traceability/test/doc sections in issue + PR
- Reviewer:
  - verifies architecture, tenant safety, tests, and docs currency

## Required Collaboration Artifacts Per Issue

- Parent relation in GitHub Relations/Sub-issues (Epic for Feature, normally Feature for Task)
- Milestone (or explicit `no-milestone` justification)
- Labels: `type:*`, `priority:*`, domain label(s), cross-cutting labels when relevant
- Traceability fields:
  - Trace IDs
  - Invariants / command-query scope / events (by issue type)
- Test expectations
- Tenant/security/privacy impact statement when relevant

Description links are allowed only as fallback/human-readable mirrors and are not the canonical hierarchy source.

## Status Transition Policy

Target project statuses:
- Backlog
- Ready
- In Progress
- In Review
- Blocked
- Done

Transition guards:
- `Backlog -> Ready`: DoR satisfied and parent relation is set for Feature/Task.
- `Ready -> In Progress`: assignee + milestone + labels present and blockers/dependencies reviewed.
- `In Progress -> In Review`: implementation + tests + docs updates complete.
- `In Review -> Done`: review approved, CI green, DoD satisfied.
- `Any -> Blocked`: explicit blocker and owner/time-to-unblock recorded.
  - **A `status:blocked` label without a written reason is not allowed** (owner, 2026-10-19 15:10, DEC-368). The
    reason is a native `blocked by` relation (`flowos issue block <N> --by <M>`, which writes GitHub's native
    relation too) **and** a comment that says why. A relation to an already-closed issue records nothing.
  - **No blocker, only no occasion → `status:deferred`**, with the condition to bring it back in a comment and
    the claim released; not `blocked`.

## Weekly Collaboration Cadence

- Backlog grooming:
  - remove duplicates/stale issues
  - ensure parent relations and milestones
- Sprint planning:
  - pick `Ready` issues by priority/risk/capacity
- Mid-sprint review:
  - inspect `Blocked` and high-risk items
- Release readiness:
  - verify milestone burnup
  - confirm traceability and docs currency before closure

## PR Collaboration Rules

- PR body must include:
  - exact headings from `.github/pull_request_template.md` (do not rename/remove)
  - `## Related Issues` with at least one linked issue reference (for example `Closes #123` or `Related: #456`)
  - `## Scope / Impact` with tenant/security/audit review checkboxes
  - `## Validation` with commands run (or explicit reason not run)
  - `## Traceability` including `Trace IDs:` plus invariants/events when the linked issue requires them
  - `## Notes` with project/metadata manual-verification notes when automation cannot verify them
  - tenant/security impact summary in the relevant template sections
- Review cannot be approved when:
  - required PR template headings are missing or renamed
  - linked issue reference is missing
  - traceability section is incomplete
  - required tests are missing without justification
  - architecture/process docs are stale for changed behavior
- **A red CI is not for review** (owner, 2026-10-19 10:40, DEC-368). The author reads the run
  (`flowos pipeline status <run-id>`), fixes it, and only a green head goes to the reviewer; the reviewer is not the
  author, and nobody merges their own PR.
- **Review identity is a rule about identities, not about a role** (owner, 2026-10-19 15:10 and 15:35, DEC-368).
  An approve counts only if **the login of the reviewer's token is not the PR's author** — the check is the
  `review identity` line of `flowos status`.
  - A PR opened by `flowos-daemon` can be approved by any agent.
  - A PR whose author is the login of the token cannot be approved with it: that is a self-review.
  - The earlier wording of 2026-10-18 14:20, «QA формально не одобряет (общий аккаунт)», is **replaced** by this
    one: the reason was the same, now stated exactly. The second accounts on the QA and Tesseract hosts are the
    owner's to set up; after they exist the rule does not change.

## Early Feedback Guardrail Chain

Use existing quality-gate issues only; do not create overlapping implementation work.

1. Local fast check
   - Command: `./dev.ps1 fast`
   - Purpose: fast local validation before deeper work
2. Local pre-push check
   - Command: `./dev.ps1 ci`
   - Purpose: catch build/test failures before PR
3. PR process guard
   - Command: `flowos pr validate <N>`
   - Purpose: reject incomplete PR body and missing process metadata
4. Authoritative CI
   - Purpose: enforce restore/build/test/lint/analyzer quality gate (daemon pipeline, reports `flowos/ci` on the PR)
5. Issue process feedback
   - Command: `flowos audit <N>`
   - Purpose: early issue-readiness feedback before implementation begins

## Repository Enforcement

- Branch protection on `main` requires:
  - `validate-pr-body` status check
  - at least 1 approving review
  - resolved review conversations
- Issue automation:
  - the `flowos` daemon polls GitHub every 60s and syncs issue metadata automatically
  - `status:needs-info` is added when required issue fields are missing; the daemon's daily schedule keeps labels in sync
  - manual re-evaluation via `flowos sync` and `flowos normalize`

## Tooling Constraints and Fallbacks

- If plugin/MCP mutation support is unavailable for GitHub planning tasks, use `gh` CLI.
- If network/sandbox constraints block required commands, use explicit escalation/approval flow.
- Prefer small idempotent command batches to reduce timeout risk.
- After automated updates, verify resulting milestone/labels/parent relations/project fields explicitly.
- Dependencies must be set via GitHub `blocked by` / `blocking` relationships, not only by text in issue body.
- When limitations materially affect execution, note them in the issue/PR and update `docs/process/tooling-limitations.md` if recurring.

## Escalation Rules

- Architecture boundary conflict:
  - pause implementation
  - add `needs-decision`
  - open/attach decision item in docs
- Tenant or security risk:
  - add `security` and/or `tenant`
  - require explicit reviewer acknowledgement before `Done`

## Definition of Ready Quick Checklist

- Clear business outcome
- Explicit acceptance criteria
- Dependencies identified
- Tenant impact identified
- Test expectations identified
- Traceability fields completed

## Definition of Done Quick Checklist

- Build and relevant tests pass (or explicit reason documented)
- Tenant/module boundaries respected
- Security-sensitive behavior not weakened
- Docs updated for changed behavior/contracts/policies
