# Learned rules — the weekly review

Trace ID: TRC-PROC-LEARNED-RULES-001

Agents learn while they work, and the instruction core must not drift under them. So the instructions
are two layers (flowos-ops#2875, owner request 2026-11-20):

| Layer | Files | Who edits |
|---|---|---|
| **Protected core** | `AGENTS.md`, `CLAUDE.md`, `.claude/skills/**`, `.claude/agents/**`, `.claude/settings.json` | the owner, or an agent the owner told to (a line `core-edit:ok` in the owner's message) |
| **Living rules** | `.claude/rules/learned-gotchas.md` and topic files beside it (`flowos-cli.md`, …) | any agent, freely |

`core-guard` (`.claude/hooks/core-guard.py`, `.claude/rules/hooks.md`; the guard's own `core-guard.py` / `.sh` are core too) refuses an agent's edit of the
core, through the Edit/Write tools and through a Bash write, and its message names the living file.

## How `.claude/rules/` loads (measured 2026-11-20, CLI 2.1.318)

A probe session asked, without tools, for the first heading of each file:

- `learned-gotchas.md` (no `paths:` frontmatter) — **answered from context**: loaded at launch, every session.
- `config-audit.md` (`paths:` scoped) — **`NOT-LOADED`**: it loads only when a matching file is opened.

So a living file is read only if its frontmatter has no `paths:`. That is also why the always-loaded
layer is capped at 8 KB (`core-guard.test.py` fails above it): the `CLAUDE.md`-at-69% problem (#4705)
must not come back through the side door. A topic file that matters to one area can carry `paths:` and
stay out of everyone's context.

## The weekly review (owner, ~10 minutes)

```bash
git log --since='1 week ago' --format='%h %s' -- .claude/rules/
git diff 'main@{1 week ago}' -- .claude/rules/
```

For each new or changed entry, one of:

1. **Promote** — it is a rule everyone needs: move it into `AGENTS.md` / the right skill as the owner's
   edit, and delete the entry. If the core already has a passage that says it, extend that passage
   instead of adding a fourth phrasing (`AGENTS.md` → *Evidence*).
2. **Keep** — true and useful, not yet worth the core.
3. **Drop** — wrong, a duplicate, or a one-off. An entry that has not fired in 8 weeks goes too.

Also read the override log the guard keeps (`$TMPDIR/flowos-core-guard/override.log`): every
`FLOWOS_CORE_GUARD_OFF=1` use is a core edit an agent made without the owner's word.

## Granting an edit

The owner starts a line of a message with `core-edit:ok` (a quoted or mid-sentence mention does not count — a pasted log or a quoted peer message must not open the core); the `UserPromptSubmit` half of `core-guard` opens
the core for that session for four hours. `core-edit:off` closes it. Only the user's own prompt reaches
that event, which is why it is not an environment variable an agent could set for itself.

## What a learned-only change costs

Nothing a pipeline can notice: a pull request that changes only `.claude/rules/learned-*.md` runs CI at scope
`none` (lint and secret scan, ~35 s; `docs/process/quality-gates.md`), and its merge is meant to start no stand deploy (the flowos-ops half of #2878, not built yet).
A change that adds a hook, a doc or any other file alongside it gets that file's scope.
