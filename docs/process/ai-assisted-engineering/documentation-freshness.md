# FlowOS Documentation Freshness Process

Trace ID: TRC-TBD-GOVERNANCE
Related: #241 (Context Research Index), #130 (Documentation Governance)

---

## Decision

**Implement Option D — Hybrid minimal process.**

PR evidence is the human-facing source of truth for documentation freshness. Commit message hints are optional. `flowos status` surfaces staleness signals for the context index. No strict commit-message enforcement.

---

## Research note: approach comparison

### Option A — Commit-message signal
Require or recommend markers like `docs-context: updated architecture context` in commit messages.

**Verdict:** Not adopted. Enforcement creates noise without improving quality. Commit messages are already scoped to the change; a separate tag duplicates information and developers bypass it under time pressure.

### Option B — PR body signal
Add a Documentation Context section to the PR template.

**Verdict:** Partially adopted. The existing PR template already requires `## Notes` and `Validation` sections. Explicit documentation impact evidence is captured there. A new mandatory section would increase friction without proportional value.

### Option C — Generated context changelog
Generate `artifacts/context-index/context-changelog.md` from commits/PRs.

**Verdict:** Deferred. FlowOS does not yet have enough commit history or a stable doc corpus to justify a changelog generator. Revisit after M2.

### Option D — Hybrid minimal process (adopted)
PR evidence declares documentation impact explicitly. `flowos status` reports the context index's freshness (fresh/stale, with expiry). No blocking enforcement beyond existing PR validation.

---

## Minimum viable process

### When a documentation or context update is required

A change requires documentation or context index regeneration when any of the following are true:

1. A new aggregate, value object, domain event, or command/query is introduced.
2. An existing behaviour, invariant, or API contract changes.
3. An architecture, persistence, eventing, or security rule changes.
4. A new module boundary is added or an existing one is modified.
5. A process rule (issue format, PR template, label taxonomy, milestone roadmap) changes.
6. A `flowos` CLI command is added, changed, or removed.

**`.claude/agents/**` and `.claude/skills/**` are documentation-impact surfaces too** — not just
`docs/**` and `AGENTS.md`/`CLAUDE.md`. Trigger 6 has a cross-repo blind spot: the `flowos` CLI's
source lives in the separate `flowos-ops` repo, so a command change there never lands as a same-PR
trigger in *this* repo — the merging PR isn't here to prompt the check. This is not hypothetical:
during the #2298 fix itself, `flowos deploy web` was documented as removed (accurate at the time),
then re-added upstream mid-session (`flowos-ops` commit 305bc11) before the fix even merged — the
CLI can move faster than a single PR's review cycle. A cross-repo consumer check now exists:
**`flowos hygiene commands [--repo <path>]`** (flowos-ops#372, merged via flowos-ops PR #373) scans
a consumer repo's `.claude/agents/**` + `.claude/skills/**` and flags any `flowos` command reference
not in the live surface — exit 2 on findings. Run it (update the CLI first with `flowos update` if
your local binary predates the merge — this doc was itself edited before a local install had picked
the command up). Until it's wired into a hook/CI gate, also keep the standing manual spot-check:
whenever you're already in `.claude/agents/**` or `.claude/skills/**` for another reason, re-verify
any concrete command reference in that file against live `flowos --help` output before leaving it
— and don't fully trust a reference even within the same session if enough time
has passed for the daemon to have auto-updated.

### Acceptable no-documentation-impact evidence

The following justify no documentation update:

- Internal refactor with no behaviour change and no interface change.
- Test-only change.
- Tooling change with no user-facing command change.
- Fix to a typo, formatting, or dead-link in existing documentation.

The PR body `## Notes` section must state one of the above explicitly when no documentation is updated.

### Context index regeneration

Regenerate the context index after any documentation, config, or template change:

```sh
flowos context rebuild
```

The index is a `.tmp/` artifact — not committed. Run `flowos status` to check the index's freshness before an AI-assisted task.

---

## Freshness signal format

Each context index entry already carries `lastIndexedUtc`. `flowos status` reports the index's overall freshness (fresh/stale, with expiry timestamp) as part of daemon health — not a per-entry `--max-age-days`/exit-code contract like the original design here described; that dedicated validator was never carried over into the current CLI.

For AI agents: if `flowos status` reports the index `stale`, treat entries as a weaker signal and re-read the source file before acting on the summary.

---

## How AI agents should use freshness signals

1. Before starting a task, run `flowos status` if the index exists.
2. If the index is reported `stale`, load and re-read source files relevant to the task directly.
3. Never treat an index summary as a substitute for verifying source files when making architecture or process decisions.
4. If the index is missing entirely, load the relevant source files directly using `docs/process/context-routing.md` as the routing guide.

---

## Interaction with existing tools

| Tool | Freshness integration |
|------|----------------------|
| `flowos status` | Reports overall index freshness (fresh/stale + expiry). |
| `flowos context rebuild` | Resets `lastIndexedUtc` for all entries. Run after doc changes. |
| `flowos pr validate <N>` | Checks PR body completeness (including the Notes doc-impact statement) — does not track doc freshness directly. |

---

## Deferred implementation

A dedicated `flowos context freshness` command that generates a machine-readable, per-entry freshness report across all docs/config/templates is deferred. Implement only if the current `flowos status` summary proves insufficient in practice after M2.
