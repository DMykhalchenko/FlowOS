# Definition of Done

Trace ID: TRC-PROC-DOD-001


A task is done only when:

- code builds
- tests pass, or reason for not running tests is stated
- test evidence is provided (commands run, results summarized) for non-trivial changes; coverage statement included when coverage tooling is active
- tenant boundaries are respected
- module boundaries are respected
- the design source was read before the code was written, and named in `Design sources reviewed:` on the issue and the PR — the module class diagram for `domain:*` work, the canon spec for `domain:ui` work — or that field says `N/A` with a reason (AGENTS.md → Architecture Rules; `flowos issue get <N>` injects whichever applies)
- every item of the issue's definition of done is met in the PR that closes it, or sits in a named layer of the issue's PR stack (one issue, a stack of PRs — never child issues cut for size) — no «not done» / «not measured» / «separate change» paragraph in a PR body, comment or final message stands in for an item, and no issue is opened for a leftover of the same task (AGENTS.md → *A task is finished by its PR, or by layers decided up front*)
- no unrelated refactoring is included
- documentation is updated when architecture or behavior changes
- security-sensitive behavior is not weakened
- **a bug or tech debt found along the way is either done in this change or filed** (flowos-ops#2887): the PR body's `## Found along the way` names each finding as `in scope: …` or `filed: <owner/repo>#N`, or says `none`; a new `TODO` / `FIXME` / `HACK` / `Workaround:` carries its issue reference on the line
- a change that changes a user path (a page, a control, a step a person takes) updates the help article of that path in the same change — `docs/help/articles/<slug>.md`, found by `pwsh scripts/tooling/help-check.ps1` (D52-H3, #9893) — or the PR body says `Help: none - <reason>`; the screenshots of an article are retaken by the capture run of the next release window, and `help-check.ps1 -Staleness` names the pages that changed after them
- unfinished user-visible behaviour merged to `main` before it is complete is gated behind a **default-off** release flag, with both flag states tested and no hotfix depending on a flag state — or `N/A` (nothing unfinished is user-visible). See `docs/process/feature-flags.md`
- **for any task that changes behavior: verified against a live database with the actual action taken (a real click, a real API call) — not a screenshot.** Agreed with Zenbook 2026-07-13, after a single shift where the most expensive bugs (a demo seed broken in 6/10 scenarios, an unreachable trust form, a GDPR erasure that left a card token while reporting `isErased: true`, a CRM row-fold that nearly deleted a live client) were invisible to green builds, green tests, diagrams, and screenshots — a screenshot proves a key *exists*, never that it *works*. This was already the `/verify` skill's practice; it is now an explicit DoD line, not just a recommendation.

Documentation currency is mandatory:

- all affected docs must be updated in the same change, not postponed
- stale or contradictory documentation means the task is not done

Testing and quality-gate governance references:

- `docs/architecture/testing-strategy.md`
- `docs/process/quality-gates.md`
- `docs/process/developer-workflow.md`
