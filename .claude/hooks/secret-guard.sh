#!/usr/bin/env bash
# PreToolUse(Read|Grep|Bash) — credential and key files are not read or sent by an agent (flowos-ops#3059). Thin wrapper: the logic lives
# in secret-guard.py. Forwards stdin; fail-open if python3 is unavailable.
dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/secret-guard.py" "$@"
fi
exit 0
