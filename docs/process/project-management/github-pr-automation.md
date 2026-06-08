# GitHub PR Automation

## Purpose

Define the conventions, rules, and fallback behavior for automated pull request creation, linking, and metadata sync in FlowOS. All automation runs through `flowos-github`; GitHub Actions workflows are thin triggers only.

---

## Branch naming conventions

`flowos-github dev start --issue <N>` and `flowos-github work start --issue <N>` generate branches following this scheme:

```
<prefix>/<slug>-<issue-number>
```

| Issue label | Branch prefix |
|-------------|---------------|
| `type:epic` | `epic` |
| `type:feature` | `feat` |
| `type:bug` | `fix` |
| `type:chore` | `chore` |
| anything else / `type:task` | `task` |

**Slug rules:** lowercase, alphanumeric and hyphens only, max 50 characters, derived from the issue title with the leading `[Type]` prefix stripped.

**Examples:**
- Issue #379 `[Improvement] Replace governance audit` → `task/replace-governance-audit-379`
- Issue #123 `[Feature] Add waitlist promotion` → `feat/add-waitlist-promotion-123`
- Issue #55 `[Bug] Booking double-charge` → `fix/booking-double-charge-55`

**Issue inference from branch name:** automation parses the trailing `-<N>` segment as the linked issue number. This is reliable only for branches created by `dev start` / `work start`. Other branches (e.g., `hotfix/*`, `chore/deps`) have no issue link unless one is declared in the PR body.

---

## PR creation rules

Use `flowos-github work finish --issue <N>` as the canonical path for PR creation. It validates git state, pushes the branch, and opens a pre-populated PR.

Use `flowos-github pr open --issue <N>` as the fallback when `work finish` cannot run (e.g., pre-push CI has not completed yet).

### When creation is safe

A PR may be auto-created when **all** of the following are true:
- The current branch is not a protected or default branch (`main`).
- No open PR already exists for this branch (duplicate check).
- The issue number can be inferred from the branch name or is passed explicitly.
- Required repository permissions are available (`contents: read`, `pull-requests: write`).

### When creation must not proceed

Do not create a PR when:
- The branch is `main` or any other protected/default branch.
- An open PR for the same branch already exists.
- Issue context cannot be inferred and is not passed explicitly.
- Required permissions are missing.

### Draft PR preference

Prefer opening a draft PR when issue metadata is incomplete (e.g., missing milestone, missing required body fields). Use `--draft` flag of `pr open`. A draft signals to reviewers that metadata is pending.

---

## PR body generation

`flowos-github pr open --issue <N>` populates the PR body from:
- The repository PR template (`.github/pull_request_template.md`)
- Issue metadata: title, trace IDs, parent relation, acceptance criteria section

The generated body includes:
- `## Related Issues` with `Closes #N` link (or `Related: #N` if no explicit close)
- `## Traceability` with `Trace IDs:` line from the issue body
- `## Scope / Impact` prefilled from issue scope/domain fields
- Remaining template sections left blank for the author to complete

Authors must fill in `## Summary`, `## Validation`, and `## Notes` before the PR is ready for review.

**Trace IDs / Validation parsing.** Automation reads `Trace IDs` from either the inline form
(`Trace IDs: TRC-001`) or a Markdown section heading (`## Trace IDs` with the value on a
following line); validation expectations are read from a `## Validation` (or Test plan /
Acceptance criteria / Definition of done) section. For `type:chore` and `domain:documentation`
issues — which carry no domain trace and often no runtime validation — absent traceability and
validation are recorded as `N/A` instead of raising a `Manual Verification Required` flag. The
project-field flag (Iteration/Quarter inferred) is retained, since those values cannot be
inferred and still warrant a human check.

---

## Duplicate PR prevention

`flowos-github pr open` checks for an existing open PR with the same head branch before creating a new one. If one exists, it prints the existing PR URL and exits without creating a duplicate.

The underlying `OpenPullRequestOperation` returns a `DuplicatePr` finding classified as `ManualOnly` when a duplicate is detected; the CLI surfaces this to the operator.

---

## PR-to-issue linking

A PR is linked to an issue when the PR body contains `Closes #N` or `Related: #N` in the `## Related Issues` section. GitHub uses this to:
- Show the PR in the issue's Development panel
- Close the issue automatically on merge (for `Closes #N`)

`flowos-github pr open --issue <N>` injects `Closes #N` by default. If the issue should remain open after the PR merges (e.g., partial implementation), replace it with `Related: #N` before merging.

---

## PR metadata sync

When a PR is opened or updated, `pr-ci.yml` runs `flowos-github pr validate --pr <N>` to check body completeness. This is enforcement-only; it does not write project fields.

Project field sync for PRs and issue board movement (Status, Priority, Domain) is handled by:
1. `flowos-github issue sync --issue <N>` on issue events — keeps issue fields current and restores empty board `Status` from lifecycle labels when possible
2. `flowos-github backlog sync` (scheduled via `metadata-sync.yml`; manual dispatch remains available) — bulk repairs drift including PRs that are project items; scheduled runs include closed issues so `Done` can be restored
3. `flowos-github work start --issue <N>` — moves the linked issue `Status` to `In Progress`
4. `flowos-github work finish --issue <N>` / `flowos-github pr open --issue <N>` — moves the linked issue and PR `Status` to `In Review`
5. `flowos-github pr merged --pr <N>` — moves the PR and closing issues `Status` to `Done`

There is no automated per-PR-event project field sync at this time. If PR fields drift before the next scheduled run, run `flowos-github backlog sync` via `metadata-sync.yml` `workflow_dispatch`.

---

## Failure and fallback behavior

| Failure | Behavior |
|---------|----------|
| Issue not found | Exit code 1, error printed, no PR created |
| Branch is default/protected | Blocked, error printed, no PR created |
| Duplicate PR exists | Exit code 0 (not an error), existing PR URL printed |
| Missing permissions | Exit code 1, permission gap listed |
| PR template missing | Warning printed; body generated without template sections |
| Incomplete issue metadata | Draft PR opened (when `--draft` is set); advisory comment posted |
| Push not yet completed | `work finish` fails fast; operator must push first and retry |

---

## Workflow integration

| Workflow | Trigger | What it does |
|----------|---------|--------------|
| `issue-process.yml` | Issue opened / labeled | Syncs label → project fields, manages `status:needs-info` |
| `pr-ci.yml` | PR opened / synchronized / reopened | Validates PR body completeness (enforcing) |
| `metadata-sync.yml` | Daily schedule + `workflow_dispatch` | Bulk backlog sync — repairs drift for all issues (and project items); scheduled runs include closed issues, manual dispatch supports `--dry-run` and `--include-closed` |

No workflow creates PRs automatically. PR creation is always operator-initiated via `flowos-github work finish` or `flowos-github pr open`.

---

## Agent operating rules

When running as an automated agent (Codex, Claude Code):

1. **Start work** with `flowos-github work start --issue <N>` (idempotent; creates branch and work context artifact).
2. **Finish work** with `flowos-github work finish --issue <N>` (validates, pushes, opens PR).
3. **Never create a PR by calling `gh pr create` directly** — always go through `flowos-github` so branch naming, body generation, and duplicate prevention are applied consistently.
4. **Never push to `main` directly.** All changes go through a feature branch and PR.
5. **Wait for push to complete** before calling `work finish` or `pr open` — the pre-push CI hook runs `./dev.ps1 ci` (full test + format) and must pass before GitHub receives the branch.
6. **Report `Manual Verification Required`** if `work finish` cannot run (environment limitation). Use `pr open` as fallback and note the gap.

---

## Dry-run validation

Before running any bulk sync in production, use dry-run to preview changes:

```sh
flowos-github backlog sync --dry-run
flowos-github backlog sync --dry-run --include-closed
```

Dry-run reports changed/unchanged/failed counts without applying any mutations. Review the output before running without `--dry-run`.
