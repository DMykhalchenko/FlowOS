# Memory hygiene — the 150-line rule

Trace ID: TRC-PROC-MEMORY-HYGIENE-001

Owner's rule, 2026-11-20 (flowos-ops#2873 / #2874). An agent's `MEMORY.md` is loaded whole at the start of
every session, so every line costs context on every turn, and a memory that only grows ends as a second
`CLAUDE.md`. The rule keeps it a snapshot of the current sprint and moves what lasts into the repository.

## After every task

1. Take the **closed ticket** out of `MEMORY.md` (a finished stack collapses to one line; detail stays in git).
2. Put the **fresh findings** under the `## Recent Findings` heading as one-line pointers: `- 2026-11-20 — <the finding> → <memory file or PR>`.
   `MEMORY.md` is the index: the finding itself, if it needs more than a line, lives in its own small memory file.

The `clear-remind` nudge that follows `flowos issue finish` / `flowos pr merge` says both.

## At about 150 lines, or before a `/clear`: the revision

1. **Confirmed more than once** (a second session, a second incident, a peer's independent measurement) → moves to
   `.claude/rules/learned-patterns.md` (entry contract in its header) and leaves memory. A fact that is a trap with a
   symptom and a check goes to `learned-gotchas.md` instead; one that belongs to a surface to a scoped topic file.
2. **Lost its relevance** (the issue is closed, the code was removed, the number was replaced by a newer one) → deleted.
3. What remains is a **clean snapshot of the current sprint, 80–100 lines**: open stacks, owner rulings that still
   apply, the pointers under `## Recent Findings`.

Hand-offs older than a week go to `ARCHIVE.md` (`docs/process/pair-mode.md`).

## The macro level — `/garden`

The per-task rules above keep the buffer short; `.claude/skills/garden/SKILL.md` is the end-of-cycle consolidation, run by
either agent when a nudge offers it (a rules file or a category of findings past its limit, a context near its budget) or at
the end of a sprint. Four steps, in order: **collect** the raw signals (memory, the known-gaps file, the living layer, the
retro-improver's proposals, open `self-improve` issues); **sort** each finding to exactly one place (tool code → an ops task;
`.claude/rules/*.md`; the core only when the pair's process changed; delete what the tool already fixed); **compress**
(merge duplicates, cause → action, the budgets); **review**. The review of repo files is the usual PR. `MEMORY.md` lives
outside the repository, so it has no diff: the gardener posts a before/after of what it removed, merged and moved, and the
partner objects there. `/retro` is the per-session half and does not repeat this funnel.

## What triggers it

- **`handoff.py write`** — the before-`/clear` moment: it prints the procedure every time and the current line count.
- **`handoff.py --nudge`** (`PostToolUse(Bash)`), two separate triggers, each once per session:
  `MEMORY.md` at `FLOWOS_MEMORY_LINES` (default 150) lines raises the revision; the context at `FLOWOS_HANDOFF_PCT`
  (default 70) percent of the window, as the status line reports it, asks for the hand-off and a `/clear`.
- **The retrospective** (`retro-nudge`, flowos-ops#2874) asks the same questions at a stop.
- **`garden-due.py`** (`SessionStart`, flowos-ops#2883) — one line when `/garden` is owed: a living rules file or `MEMORY.md`
  over its limit (the table above), or **five open `self-improve` issues of one kind** (`cli-gap`, `instruction-gap`,
  `tool-bug`) in the ops backlog. Silent otherwise, and each set of reasons at most once a day. The nudges before a `/clear`
  (`clear-remind`, `handoff --nudge`) say «run `/garden`, then `/clear`».

A hook cannot edit memory and cannot clear the context: it says what to do, the agent does it, and `/clear` stays the
owner's command.

## Size limits — one table

The numbers live once, in `.claude/hooks/size_limits.py`; `size-guard.py` (a `PostToolUse` hook on `Edit|Write`),
`handoff.py` and `core-guard.test.py` read them, and `size-guard.test.py` fails when this table and that file disagree.

| Class | Files | Limit | Why this one |
|---|---|---|---|
| memory | `MEMORY.md` (per user, outside the repository) | target 100 · warn 120 · revision 150 lines | loaded whole every session; the revision ends at the target, the hook warns at the warning line, the hand-off nudge calls the revision due at the last |
| core | `AGENTS.md` | no line budget · 50 KB | read whole by every session; the rule stays there, its reason goes to `docs/process/agent-rules/` |
| living-always | `learned-gotchas.md`, `learned-patterns.md`, `flowos-cli.md` | 80 lines · 8 KB | no `paths:` scope, so in every context |
| living-scoped | every other `.claude/rules/learned-*.md` | 100 lines · 10 KB | loaded only where its `paths:` match |
| reference | `hooks.md`, `config-audit.md` | no line budget · 100 KB | path-scoped reference documents with one very long line per hook (`hooks.md`: 187 lines, 72 KB): a line count says nothing about them |

Measured on origin/main, 2026-11-20: every rules file is inside its class today (`learned-tests-and-build.md`, 90 lines,
is why a scoped topic file may have 100). The guard **warns**, it does not fail a build: a lesson that pushes a file over
its limit is a reason to compress, not a red `main`. The warning reaches the agent as `additionalContext`, once per file
per session; a plain stderr line would never arrive (a `PostToolUse` hook's stdout and stderr do not).

## Limits

The hand-off is stored per project **and who** — `FLOWOS_SESSION_NAME` when set, else the pid of the nearest `claude`
ancestor (a `/clear` keeps the process) — mode 0600 in a 0700 directory,
and a file that is not this user's or is group/world-writable is never injected: it reaches the next context as
`additionalContext`, so it must be this user's alone. Pair mode is restored only from the owner's own `/pair-work`
prompt (recorded on `UserPromptSubmit`), never from what an agent wrote.

The revision criterion «confirmed more than once» is a judgement the agent makes from its own memory entries; no
hook counts confirmations. The memory directory is per user and per machine (`~/.claude/projects/<project>/memory/`),
so the line count is read from the host the session runs on.
