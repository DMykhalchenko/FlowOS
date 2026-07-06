# Milestone Closure Runbook

Trace ID: TRC-PROC-MILESTONE-CLOSURE-001


## Purpose

Define the required steps to close a FlowOS milestone after its release has shipped. This runbook is the canonical Phase 8 handoff gate between "release published" and "milestone closed."

## Trigger

Run this runbook when a GitHub Release for the milestone has been published and the milestone is no longer accepting new scope.

## Steps

### 1. Confirm the release tag exists

Verify a GitHub Release and a clean SemVer tag (`vMAJOR.MINOR.PATCH`) have been published for this milestone.

```sh
gh release list --repo DMykhalchenko/FlowOS
gh api repos/DMykhalchenko/FlowOS/git/refs/tags | python3 -c "import json,sys; [print(t['ref']) for t in json.load(sys.stdin)]"
```

If only a descriptive alias tag exists (e.g. `v0.1.0-foundation`) but no clean tag, add the alias:

```sh
gh api -X POST repos/DMykhalchenko/FlowOS/git/refs \
  -f ref="refs/tags/vX.Y.Z" \
  -f sha="<same-sha-as-descriptive-tag>"
```

### 2. List all open issues in the milestone

```sh
gh issue list --repo DMykhalchenko/FlowOS \
  --milestone "<milestone-title>" \
  --state open \
  --json number,title
```

### 3. Triage each open issue

For each open issue, apply exactly one of:

| Situation | Action |
|-----------|--------|
| Work is done, release covers it | Close the issue |
| Genuine carryover — work started but incomplete | Move to the next active milestone |
| Future scope, not started, unrelated to release | Move to no-milestone or a future milestone |

```sh
# Move to next milestone
gh issue edit <N> --repo DMykhalchenko/FlowOS --milestone "<next-milestone-title>"

# Remove milestone (future scope)
gh api -X PATCH repos/DMykhalchenko/FlowOS/issues/<N> -F milestone=null
```

Do not leave issues assigned to a closed milestone.

### 4. Confirm zero open issues remain

```sh
gh api repos/DMykhalchenko/FlowOS/milestones/<number> --jq '.open_issues'
```

Expected output: `0`. Do not proceed until this is confirmed.

### 5. Close the milestone

```sh
gh api -X PATCH repos/DMykhalchenko/FlowOS/milestones/<number> -f state=closed
```

### 6. Sync project fields for moved issues

Run a sync to update project fields for any issues that were moved to a new milestone (no dry-run mode — it's safe to run directly, and each pass also re-normalizes Status/Priority/Domain/Owner Role/Team/Risk/Readiness/Trace IDs for every open issue):

```sh
flowos sync
```

This ensures `Target Milestone` (and the other project fields) reflect the new assignment.

### 7. Record the closure

Post a brief note on the milestone's tracking issue or the release issue comment listing:
- what was closed with the release
- what was moved and where
- what was deferred to no-milestone and why

---

## Post-closure verification checklist

- [ ] Milestone state is `closed` in GitHub
- [ ] No open issues remain assigned to the closed milestone
- [ ] Carryover issues are assigned to the correct next milestone
- [ ] Deferred issues are either no-milestone or in a future milestone with justification
- [ ] Clean SemVer release tag (`vMAJOR.MINOR.PATCH`) exists
- [ ] Project fields for moved issues are up to date (`backlog sync` applied)

---

## References

- `docs/architecture/sdlc.md` — versioning and release policy
- `docs/process/project-management/issue-traceability-rules.md` — trace coverage requirements before milestone closure
- `docs/process/project-management/delivery-lifecycle.md` — full delivery lifecycle phases
