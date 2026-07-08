#!/usr/bin/env bash
# PreToolUse(Bash) hook — flowos-first process guard.
# Thin wrapper: the logic lives in flowos-first-guard.py (single source of truth,
# shlex-based parsing). Forwards stdin to it. Fail-open if python3 is unavailable —
# a guard must never wedge legitimate work.

dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/flowos-first-guard.py"
fi
exit 0
