# FlowOS Documentation Freshness Process

Trace ID: TRC-TBD-GOVERNANCE
Related: #241 (Context Research Index), #130 (Documentation Governance)

---

## Decision

**Implement Option D — Hybrid minimal process.**

PR evidence is the human-facing source of truth for documentation freshness. Commit message hints are optional. Generated validation reports from `flowos-context index validate` surface staleness signals. No strict commit-message enforcement.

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
PR evidence declares documentation impact explicitly. `flowos-context index validate --max-age-days 7` reports stale index entries. No blocking enforcement beyond existing PR validation.

---

## Minimum viable process

### When a documentation or context update is required

A change requires documentation or context index regeneration when any of the following are true:

1. A new aggregate, value object, domain event, or command/query is introduced.
2. An existing behaviour, invariant, or API contract changes.
3. An architecture, persistence, eventing, or security rule changes.
4. A new module boundary is added or an existing one is modified.
5. A process rule (issue format, PR template, label taxonomy, milestone roadmap) changes.
6. A `flowos-github` command or `flowos-context` command is added, changed, or removed.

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
./.flowos-tooling/bin/flowos-context index build
./.flowos-tooling/bin/flowos-context guide build
```

The index is a `.tmp/` artifact — not committed. Run `flowos-context index validate` to check for stale entries before an AI-assisted task.

---

## Freshness signal format

Each context index entry already carries `lastIndexedUtc`. The validator reports stale entries:

```sh
./.flowos-tooling/bin/flowos-context index validate --max-age-days 7
```

Exit code 0 = valid and fresh. Exit code 2 = missing paths or schema violations. Stale entries (beyond max age) are `[STALE]` warnings — not blocking.

For AI agents: treat any entry with `lastIndexedUtc` older than 7 days as a hint to re-read the source file before acting on the summary.

---

## How AI agents should use freshness signals

1. Before starting a task, run `flowos-context index validate` if the index exists.
2. If `[STALE]` warnings appear for files relevant to the task, load and re-read those source files directly.
3. Never treat an index summary as a substitute for verifying source files when making architecture or process decisions.
4. If the index is missing entirely, load the relevant source files directly using `docs/process/context-routing.md` as the routing guide.

---

## Interaction with existing tools

| Tool | Freshness integration |
|------|----------------------|
| `flowos-context index validate` | Reports stale entries based on `lastIndexedUtc`. |
| `flowos-context index build` | Resets `lastIndexedUtc` for all entries. Run after doc changes. |
| `flowos-github pr evidence` | Captures PR-level evidence — does not track doc freshness directly. |
| `flowos-github process audit` | Checks process compliance — does not check doc freshness. |

---

## Deferred implementation

A `flowos-context freshness report` command that generates a machine-readable freshness report across all docs/config/templates is deferred. Implement only if manual `index validate` proves insufficient in practice after M2.
