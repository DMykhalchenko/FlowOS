#!/usr/bin/env bash
# PreToolUse(Bash) — destructive git/gh/rm forms, branch-aware (flowos-ops#3059). Thin wrapper: the logic lives in danger-guard.py.
# Forwards stdin; fail-open if python3 is unavailable.
dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/danger-guard.py" "$@"
fi
exit 0
