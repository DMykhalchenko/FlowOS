#!/usr/bin/env bash
# PreToolUse(Bash) hook — git-add-guard (#2318).
# Thin wrapper: the logic lives in git-add-guard.py (single source of truth,
# shlex-based parsing). Forwards stdin to it. Fail-open if python3 is unavailable —
# a guard must never wedge legitimate work.

dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/git-add-guard.py"
fi
exit 0
