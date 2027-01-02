# Delivery Lifecycle

Trace ID: TRC-PROC-DELIVERY-001

## Purpose

Define the FlowOS delivery lifecycle **as it is actually run** — so that an agent reading this does the real thing, and does not go looking for a ceremony that has never taken place.

## What this document used to describe, and why it no longer does

It described **eight phases**, four of which were calendar ceremonies of a human team: *Quarterly Planning*, *Monthly Refinement*, *Iteration Planning* and *Iteration Closeout*, each with a prescribed cadence and a required output.

**None of the four ever happened, not once.** The reports they were supposed to produce sat unchanged at 2026-06-10, announcing "M0 Quality Gates" while the project was on M5 — which is how we know. They are removed rather than rescheduled: **a plan nobody executes is not a plan, it is a lie with a heading**, and a document that prescribes a ritual nobody performs does not merely fail to help — it reassures, which is worse. See `planning-cadence.md` for the rhythm that *is* real (a pull-based flow and one weekly scheduled report with no human owner).

What remains below is what actually happens, every time.

---

## 0. Where the work comes from

**Two streams, and only one of them is a backlog.**

- **Planned** — features, epics, debt. Pulled with `flowos plan next --agent <session-name>`, which atomically claims the issue so two agents cannot take the same one (flowos-ops#552).
- **Discovered by running the product** — and this is where the most valuable work has come from. A broken demo seed, a trust form with no inbound link, a weekly-red `main`, a GDPR erasure that kept the card token, a fold that nearly deleted the client card: **every one of them invisible to a green build, a green suite, a diagram and a screenshot.** No refinement would have found them, because they did not exist as thoughts until someone ran the app and pressed a key.

  When you find one: **file it and fix it.** Do not park it for a triage that will not come. `flowos issue create` then `flowos issue start` in the same session is the correct shape for this stream — it is not a process failure, it is the process working.

## 1. Design

Before any non-trivial domain work: bounded context → workflow → aggregate → entities/value objects → commands/queries → domain events → invariants and typed errors → tenant rules. **Only then** persistence, API, UI.

- Read the module's class diagram before proposing the model; name it in `Diagrams reviewed:` (AGENTS.md → *Architecture Rules*). What it is uniquely good for: showing **where sibling aggregates diverge** — a field one carries and its neighbour does not, which the code hides because you read one file at a time.
- Do **not** start from database tables, EF migrations, CRUD pages, DTOs or UI forms.
- For UI: the docs/ui canon check is a **hard gate before code**, not a review afterthought (`/frontend-ux` Step 2).
- Separate design from implementation when the domain is unstable; a design task may be a child of a Feature or Epic.

## 2. Implementation

- `flowos issue start <N>` — branch, work-context, status.
- Implement only `Ready` / `In Progress` issues. Keep the PR linked to the exact implementation issue.
- **Verify against a live database, with the actual action taken** — a real click, a real API call. This is a Definition-of-Done requirement, not a nicety: *a screenshot shows a key that exists; it never shows a key that works.* Every defect listed in §0 survived a green test suite and was caught only here.

## 3. PR review

- `flowos issue finish <N>` / `flowos pr open` — never `gh pr create`.
- `flowos pr validate <N>` — PR body completeness and exact issue traceability (also runs in CI).
- Merge with **`flowos pr merge <N>`** — the only path that gates on CI. It refuses a head with no conclusive run, refuses a failed one, and pins the verified head sha.
- Reviewer auto-assignment already works; leave it alone.
- Merging is continuous and stays so; it never waits for a release. What a build needs to reach
  **production** is in `release-windows.md`: verified on staging and a green `ci`, on any day.

## 4. Milestone closeout

Purpose:
- confirm release tag exists and follows SemVer policy
- triage all open issues remaining in the milestone
- move carryover to next milestone; defer unstarted future scope to no-milestone
- close the milestone only after open issue count reaches zero
- sync project fields for moved issues

Required command sequence:

```sh
# Review open issues still in the milestone
gh issue list --milestone "<milestone-title>" --state open

# Apply field sync after issue moves (no dry-run mode — safe to run directly)
flowos sync

# Close the milestone
gh api -X PATCH repos/DMykhalchenko/FlowOS/milestones/<number> -f state=closed
```

Full runbook: `docs/process/project-management/milestone-closure-runbook.md`

---

## Tooling Limitation Rule

If Project v2 or Relations mutation is unavailable, run read-only audit scripts, then follow manual fallback steps from automation output. Do not claim mutation success without post-condition verification.

## References

- `docs/process/project-management/github-projects-governance.md`
- `docs/process/project-management/project-health-dashboard.md`
- `docs/process/project-management/release-windows.md` — what a build needs to reach production, the hotfix lane, freezes
- `docs/process/tooling-limitations.md`
