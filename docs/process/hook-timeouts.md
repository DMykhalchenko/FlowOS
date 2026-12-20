# Hook timeouts and async handlers

Trace ID: TRC-PROC-HOOKS-TIMEOUT-001

Source: flowos-ops#3062 (layer 1 of the hooks audit of 2026-11-22). The wiring is `.claude/settings.json`; the rules for the hooks themselves
are `.claude/rules/hooks.md`; `.claude/hooks/settings-hooks.test.py` keeps this table true.

## Why

68 handlers had no `timeout`, so a hung `flowos` or `gh` call inside `board-gate`, `grant-check` or `session-bootstrap` held the whole session
until the harness default (600 s). About twelve handlers run on every `PostToolUse(Bash)`, and the ones that only write a log ran in the
foreground of the call.

## What a timeout does (measured, CLI 2.1.322, 2026-11-23)

A throwaway settings file with a `PreToolUse(Bash)` hook `sleep 8; exit 2` and `"timeout": 2`, then `claude -p` asked to run `echo PROBE_TOOL_RAN`:
the hook was killed at 2 s and **the tool ran**. Control, the same hook without the sleep (`exit 2` at once): **the tool was blocked**. So a guard
that exceeds its timeout fails OPEN, and a guard that answers in time still refuses. That is why a timeout is set above the hook's own limits: a
guard killed mid-answer fails open for the wrong reason.

## The table

| Handler | Timeout | Why |
|---|---|---|
| `block-push-main` | 15 s | git 5 s + `gh pr list` 8 s inside |
| `grant-check` | 15 s | `flowos grant check` 10 s inside |
| `block-edit-on-main` | 15 s | three git calls of 5 s |
| `board-gate --pr-gate` | 30 s | `flowos issue get` 20 s + git inside |
| `watch-gate`, `flowos-first-guard`, other `board-gate` modes, `core-guard`, `flowos-edit-guard` | 10 s | local, `ps`/`pgrep`/git 3 s each |
| `filter-build-output`, `git-add-guard`, `msg-send-guard` | 5 s | pure rewrites and reads |
| `session-bootstrap` | 45 s | `flowos status` 8 + `node list` 6 + usage 6 + `review list` 8 + pending reviews 12 |
| `grant-redeem`, `grant-key-issue` | 20 s | `flowos grant …` 15 s inside |
| `notify-attention` | 35 s | `flowos msg send` 15 s, twice |
| `handoff --prompt`, `stage-hint` | 15 s | a list read (8 s) behind a cache / git |
| `garden-due`, `handoff --nudge`, `session-end-reap-watch`, `retro-nudge --stop` | 10 s | `gh` 6 s / git 5 s / TERM + 2 s + KILL |
| the cloud setup (`CLAUDE_CODE_REMOTE`) | 120 s | `setup.sh` and `start-docker.sh`, only in a remote session |
| every other handler | 5 s | a local read or a local write |

## Async

`async: true` only for handlers that decide nothing and print nothing the turn needs: `skill-invoke-log`, `subagent-stop-log`, `review-denied-log`,
`instructions-loaded-log`, `retro-nudge --record`, `flowos-heartbeat`. (`commit-route` was async from #3062 until 2026-12-20: with `async` and `if` it recorded nothing live.) **A guard is never
async** (an async hook cannot block), nor is anything on `UserPromptSubmit`, nor `board-gate-read` (the next call may be the gated Edit).

## Measured: a Bash call before and after

The handlers of one event run in parallel, so a call waits for the slowest synchronous one. Median of three runs per handler on one host
(flowos-dev-host), a sample payload for `ls` and for `git commit`:

| | Pre (4 handlers) | Post, `ls` (10) | Post, `git commit` (12) |
|---|---|---|---|
| slowest synchronous handler | 74 ms | 83 ms (`handoff --nudge`) | 82 ms (`handoff --nudge`) |
| handlers off the path | 0 | 2 (`retro-nudge`, heartbeat) | 3 (+ `commit-route`, 1 ms) |

**No change on the typical call, said plainly:** `commit-route` matched `git commit` only when this was measured and took 1 ms, so moving it to async removes almost
nothing from the path, and the timeouts change no handler that answers in time. What changed is the worst case: before, a hung dependency held a
call for the 600 s default; now a guard is bounded at 10–30 s and then fails open, a non-guard at 5 s.
