#!/usr/bin/env bash
# PreToolUse(Bash) hook — block backtick/$() inside DOUBLE quotes in the prose-carrying CLI
# commands (`flowos msg send`, `flowos issue create`, `gh issue/pr create`).
# Thin wrapper: the logic lives in msg-send-guard.py (single source of truth, quote-state
# aware). Forwards stdin to it. Fail-open if python3 is unavailable — a guard must never
# wedge legitimate work (flowos-ops#799, flowos-ops#834).

dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/msg-send-guard.py"
fi
exit 0
