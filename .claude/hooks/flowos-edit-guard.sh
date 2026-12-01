#!/usr/bin/env bash
# PreToolUse(Edit|Write|NotebookEdit; and Bash with --bash-gate, flowos-ops#3060) hook — flowos-edit-guard. Thin wrapper: logic
# lives in flowos-edit-guard.py (single source of truth). Forwards stdin; fail-open if
# python3 is unavailable (a guard must never wedge legit work).

dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/flowos-edit-guard.py" "$@"
fi
exit 0
