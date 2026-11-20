#!/usr/bin/env bash
# PreToolUse(Edit|Write|NotebookEdit|Bash) and UserPromptSubmit — the protected instruction core
# (flowos-ops#2875). Thin wrapper: the logic lives in core-guard.py. Forwards stdin and its first
# argument; fail-open if python3 is unavailable.
dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/core-guard.py" "$@"
fi
exit 0
