# Hooks added by the 2026-11-22 hooks audit

Trace ID: TRC-PROC-HOOKS-AUDIT-001

The audit of `.claude/hooks` on 2026-11-22 became a stack of five issues in flowos-ops. `.claude/rules/hooks.md` is at its size ceiling
(`size_limits.py`: 100 KB), so the hooks that stack adds are described here, one section each, and `hooks.md` points to this file. The wiring is
`.claude/settings.json`; every hook is protected core (`core-guard`, flowos-ops#3063), so a change needs the owner's `core-edit:ok`.

| Layer | Issue | What | Where |
|---|---|---|---|
| 1 | #3062 | timeouts, async, the watch-gate test | `docs/process/hook-timeouts.md` |
| 2 | #3063 | `core-guard` on every hook, `config-watch` | `hooks.md` → `core-guard`, `config-watch` |
| 3 | #3059 | `secret-guard`, `danger-guard` | below |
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

## secret-guard and danger-guard (flowos-ops#3059)

`permissions.deny` is a PREFIX match. `Read(.env)` is denied and `cat .env` is not; `rm -rf *` is denied and `env rm -rf x`, `bash -c 'rm -rf x'` and `find x -delete`
are not; nothing guarded `~/.ssh`, `~/.flowos/tokens/*.pat`, `~/.aws`, `~/.config/gh`, `git reset --hard`, `git clean -f`, `git checkout -- .`, `git branch -D`, a force-push
of another branch or `gh repo delete`. Both guards read the command with **`shell_segments.py`** (shared): `shlex` with punctuation, so a quoted string stays one word (a
commit message that says «don't cat .env» is text), `( ) ; | & < >` split commands, a command substitution (`GH_TOKEN=$(cat …) gh …`) becomes its own command, leading
assignments and `env`/`sudo`/`timeout`/`nohup` wrappers are dropped, and a `bash -c '…'` string is read in turn (three levels). Ports of `protect-secrets`,
`block-dangerous-commands` and `git-safety` of karanb192/claude-code-hooks (MIT), with the FlowOS paths added. Both are guards: synchronous, exit 2 with the reason and the safe
form, fail-open on a payload or a bug they cannot read, and a logged **leading** `FLOWOS_SECRET_GUARD_OFF=1` / `FLOWOS_DANGER_GUARD_OFF=1` for a genuine exception — which is a
speed bump and not a barrier against an agent that types it (the command is the agent's): the barrier is that it is visible and logged.

**`secret-guard`** — `PreToolUse(Read|Grep)` by path and `PreToolUse(Bash)` by command, 10 s. Protected: `.env` and `.env.*` (not `.example/.sample/.template/.dist`), the
repo's `secrets/`, `~/.ssh` (not `*.pub`), `~/.aws`, `~/.config/gh`, `~/.gnupg`, `~/.kube/config`, `~/.docker/config.json`, `~/.npmrc`, `~/.pypirc`, `~/.netrc`,
`~/.git-credentials`, `~/.config/sops/age`, `/run/age`, `~/.flowos/tokens` and the `*.pat` / `review-token` files, `~/.config/flowos/grant-secret`, and any `*.pem`, `*.key`, `*.p12`,
`*.pfx`, `*.kdbx`, `id_rsa`/`id_ed25519`/`id_ecdsa`. Named by literal path, `~`, `$HOME`, `..`, or a glob (expanded against the real filesystem; a pattern for the `.env` family is
the family even when it matches nothing yet). A program that READS or SENDS one is refused: a reader (`cat head grep sed awk base64 xxd strings jq …`), a copy or transfer (`cp mv scp
rsync tar curl wget nc dd tee …`), an editor, `source`, a `< path` redirect, `find … -exec`, or an interpreter whose `-c` text names the path. Listing, `stat`, `test -f` and
`ssh -i <key>` pass. The refusal says a FlowOS credential is used through its tool (`flowos pr review` finds its own review credential). **This closes `GH_TOKEN=$(cat
~/.flowos/tokens/x.pat) gh …`, the per-command token habit of the older instructions** — `flowos pr review` and `flowos grant` are the way. Limits: a path built at run time, `eval`, a
script file and `xargs` are not seen. Tests `secret-guard.test.py`: 10 Read and 5 Read-allowed cases, Grep, 28 refused and 20 allowed commands, the override and its log, and a
bogus protected list that lets the same path through (the instrument can answer «no»); mutation: readers not checked → 26 fail.

**`danger-guard`** — `PreToolUse(Bash)`, unconditional (an `if` would miss `env rm`), 20 s. **Branch- and tree-aware** (it asks git, 3 s per call): `git reset --hard` is refused on
`main`/`master`/`release/*` and on a tree with changes, and passes on a clean feature branch; `git checkout -- .` / `git restore .` only with changes; `git clean -f/-d/-x` always (except `git clean -f -- <one untracked file>` that a dry run lists exactly, flowos-ops#3115)
(`-n` passes); `git push --force`/`-f`/`+refspec` anywhere (use `--force-with-lease`), **`--force-with-lease` only onto the checked-out non-protected branch — own feature branch
stays allowed**, any force or delete onto a protected branch; `git branch -D` of a protected or the current branch, and of another branch only when it holds commits on no remote
and its PR is not merged (`gh pr list --head … --state merged`, 8 s; unreadable counts as not merged); `gh repo delete`, `gh api -X DELETE repos/…`; `rm -r` and `find -delete`
outside `/tmp`, `$TMPDIR`, `.tmp/` and build output (`bin obj node_modules TestResults …`), and `/`, `~`, `.`, `..`, `*` always; `mkfs`, `dd of=/dev/…`, `chmod/chown -R /`. Outside a repo
or on a timeout the tree-aware rules cannot measure and the command passes. Tests `danger-guard.test.py` run against a throwaway repository with a bare origin (feature, pushed,
merged and unpushed branches, a dirty and a clean tree): 38 allowed (clean tree, feature branch) and 35 refused commands, 5 more refused only because the tree has changes, the protected/other-branch cases, the override, and a bogus protected list (the
instrument can answer «no»); mutation: `rm` not checked → 8 fail, `push` not checked → 12, `bash -c` not unwrapped → 3.
- **`review-denied-log`** (flowos-ops#3151) — the pending-review prompt line («review waiting on you … review it this turn») repeated on every prompt for a PR whose `flowos pr review` the auto-mode classifier had refused («Destructive or Unwanted Actions»), so the agent could neither obey it nor silence it (six PRs, one session, 2026-11-25). `PermissionDenied` (`matcher: Bash`, `async`, timeout 5) fires only when the CLASSIFIER denies a call — not for a `deny` rule, a PreToolUse hook or a dialog the user declined (code.claude.com/docs/en/hooks.md; payload `tool_name`, `tool_input`, `tool_use_id`, `reason`). When the denied command is `flowos|gh pr review <N>` it appends one row (repo from `--repo`, else the working directory's `origin`; number; the classifier's reason; 8 characters of the session) to `$TMPDIR/flowos-reviews/denied.jsonl`, and prints nothing. `pending_reviews.prompt_output` (called from `handoff.py --prompt`) then says it ONCE per PR per session — refused by the permission classifier, with the reason, «post the findings to the owner in chat, or the owner approves or reviews it» — and stays silent about that PR for the rest of the session; a PR with no refusal keeps the ordinary line on every prompt, a refusal older than 12 hours no longer counts, and the SessionStart banner still counts the PR for the next session. Tests `review-denied-log.test.py` (the hook as a subprocess, then the prompt); mutation: the reader ignoring refusals → 4 checks fail, the hook's command pattern broken → the log test fails. **Limit:** the event and its payload are read from the docs and exercised by tests built from them; no real classifier denial was triggered when this was written (that needs a real review submission), so `denied.jsonl` staying empty after a refused review would mean the payload differs — check `reason` and `tool_input.command` there first.
