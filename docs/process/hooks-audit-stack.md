# Hooks added by the 2026-11-22 hooks audit

Trace ID: TRC-PROC-HOOKS-AUDIT-001

The audit of `.claude/hooks` on 2026-11-22 became a stack of five issues in flowos-ops. `.claude/rules/hooks.md` is at its size ceiling
(`size_limits.py`: 100 KB), so the hooks that stack adds are described here, one section each, and `hooks.md` points to this file. The wiring is
`.claude/settings.json`; every hook is protected core (`core-guard`, flowos-ops#3063), so a change needs the owner's `core-edit:ok`.

| Layer | Issue | What | Where |
|---|---|---|---|
| 1 | #3062 | timeouts, async, the watch-gate test | `docs/process/hook-timeouts.md` |
| 2 | #3063 | `core-guard` on every hook, `config-watch` | `hooks.md` → `core-guard`, `config-watch` |
| 4 | #3060 | tests cannot be deleted, moved away or ignored without a reason | below |
| 5 | #3061 | `spawn-budget`, `instructions-audit`, `tool-failure-log` | below |

## spawn-budget (flowos-ops#3061)

`PreToolUse(Agent|Task)`, `spawn-budget.py` + `.sh`, thresholds in **one module**, `spawn_budget_limits.py` (`ASK_AT = 8`, `DENY_AT = 30`; tests
import them, nothing else copies them). A subagent is a full model session billed to the same account and nothing counted them. The hook counts
`Agent` calls per session (`$TMPDIR/flowos-spawn-budget/<session>.json`, a count and never a prompt) and answers with `permissionDecision`: silent
below `ASK_AT`, **`ask`** from it (the count and «is another one wanted?»), **`deny`** from `DENY_AT` (the count and the way out). The person who
launches the session can lower or raise the thresholds with `FLOWOS_SPAWN_ASK_AT` / `FLOWOS_SPAWN_DENY_AT` in Claude Code's own environment — a
hook cannot be given an environment by the agent it guards, so there is no switch the agent can flip. Idea source: `subagent-spawn-cap` of
karanb192/claude-code-hooks (MIT), ported. It is a guard, so it is synchronous (timeout 10 s) and fails open on an unreadable state or payload.
`--report` prints sessions and the highest count. The numbers 8 and 30 are a first guess, not a measurement: read them from `--report` after a few
sessions and move them in the constants module. Tests `spawn-budget.test.py`.

## instructions-audit (flowos-ops#3061)

`PostToolUse(Edit|Write|NotebookEdit)`, `instructions-audit.py` + `.sh`. `.claude/rules/*.md` and the auto-memory files are loaded into future
sessions as instructions and agents are allowed to write them, so what an edit puts there is read as the project's own words. For an edit of such a
file the hook scans the text the edit ADDS (an Edit's `new_string`, a Write's `content`) for **invisible text** (zero-width characters, bidi
overrides and isolates, tag characters, a byte-order mark: Unicode category `Cf`, `U+E0000–E007F`, `U+180E`, `U+2028/9`) and **fetch-and-run** lines
(`curl|sh`, `wget|bash`, `base64 -d | sh`, `eval "$(curl …)"`). **Warn only**, as `additionalContext` (a PostToolUse hook's plain stdout never
reaches the agent), once per file per finding per session; it never blocks and never locks the session, because agents are allowed to write
`learned-gotchas.md`. A documentation file may quote such a line (`hooks.md` does), and the warning says so. Limit: a Write is scanned whole, so an
old line that was already in the file is reported once. Idea source: `instructions-audit` of karanb192/claude-code-hooks (MIT), ported without its
session lock. Tests `instructions-audit.test.py`, with clean-file controls for rules and memory and near-miss controls (`curl -o`, `curl | grep`,
the word in prose).

## tool-failure-log (flowos-ops#3061)

`PostToolUseFailure`, matcher `.*`, `tool-failure-log.py` + `.sh`, **async** (it writes and prints nothing). One row per failed tool call in
`$TMPDIR/flowos-tool-failures/<session>.jsonl`: time, 8 characters of the session, the tool, the command **family** (`git push`, `flowos pr`,
`dotnet test`; for a Bash command the first word and, for a known tool, its verb — never the arguments) and the first line of the error, scrubbed
by `retro-improve.py`'s own `scrub` (one list of secret shapes) and cut to 120 characters. **`retro-improve.py` reads that file into its digest**:
a section «Tool failures by command» with the count per tool/family and the commonest error of each (`- none` when the session has no log, which
also covers a host without the hook). `--report [session]` counts by tool and family. **What this event cannot give:** a failure of a hook is not
a tool failure, so the «rate per hook» the issue mentions is not observable here, and `--report` and this section say so instead of printing a
zero. Tests `tool-failure-log.test.py` (a mutation that turns the scrub off fails one check) and the digest case in `retro-improve.test.py`.

## Tests that vanish or are switched off — flowos-edit-guard (flowos-ops#3060)

`flowos-edit-guard` refused only a `[Fact(Skip = "…")]` with no `#N`. Two more shapes made a red suite green without fixing it, and a third hid a skip:

- **`--bash-gate`** (new mode of `flowos-edit-guard.py`; `PreToolUse(Bash)`, wired with one `if` handler each for `rm`, `git rm`, `mv`, `git mv` and `find`, 10 s):
  refuses a command that takes a file under `tests/` away — `rm` / `git rm` (incl. `--cached`) of a test or a directory of them, `mv` / `git mv` of a test **out of
  `tests/`** or to a backup name (`.bak .orig .old .disabled .skip .tmp ~`), `find tests … -delete` / `-exec rm`. A rename or move INSIDE `tests/`, a copy, a read, and
  build output under `tests/` (`bin`, `obj`, `TestResults`, `node_modules`, `__pycache__`, `playwright-report`) pass. The command is read with `shlex`, segment by
  segment (`&&`, `||`, `;`, `|`, newline), through `sudo`/`env`/`timeout`/`nohup` wrappers, `git -C`, `cd tests/Unit && rm X.cs`, and a heredoc body is text.
  The way out is written in the refusal: an obsolete test is deleted in a PR that says so under `## Found along the way`, with `# flowos-guard:allow` in the
  command or a LEADING `FLOWOS_GUARD_OFF=1` (not one later in the line). **Limits, stated:** a path built at run time (`$DIR`, a glob the shell expands) is not
  seen, and `if` in settings.json does not see through `env`/`timeout` wrappers (`hooks.md`).
- **Skip and Ignore in an edit** (the existing Edit/Write mode): a verbatim or interpolated Skip (`Skip = @"…"`, `$"…"`) without `#N` is refused (the plain-quote
  pattern read it as no Skip at all); a Skip whose reason is a constant (`Skip = Reasons.Flaky`) is refused, because it hides whether a `#N` is there (attributes only —
  `Skip = x` as an ordinary assignment is not touched); a bare `[Ignore]` or one with no `#N` is refused. Removing a skip adds nothing and stays allowed; comment
  and doc lines that name `Skip` / `[Ignore]` are not skips.

Tests `flowos-edit-guard.test.py`: 16 refused and 8 allowed attribute cases, 18 refused and 15 allowed command cases (build output, in-`tests/` renames, reads,
a quoted `rm` in an `echo`, a heredoc body), the marker and the leading override, and the run-time-path limit as a case that passes. Mutation-checked: with `rm`
not read 13 cases fail, with `[Ignore]` not read 2.
