#!/usr/bin/env bash
# PreToolUse(Edit|Write|NotebookEdit, and Bash for --pr-gate) — the board is viewed before UI work
# starts and before the PR opens (#8412). Thin wrapper: the logic lives in board-gate.py.
# Forwards stdin and its first argument; fail-open if python3 is unavailable.
dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/board-gate.py" "$@"
fi
exit 0
