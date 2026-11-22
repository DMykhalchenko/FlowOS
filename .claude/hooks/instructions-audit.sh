#!/usr/bin/env bash
# PostToolUse(Edit|Write|NotebookEdit) — hidden characters and download-and-run lines in rules and memory files (flowos-ops#3061).
# Thin wrapper: the logic lives in instructions-audit.py. Fail-open if python3 is unavailable.
dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/instructions-audit.py" "$@"
fi
exit 0
