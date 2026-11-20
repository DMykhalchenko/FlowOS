#!/usr/bin/env bash
# PostToolUse(Edit|Write) — the size guard for MEMORY.md and the rules layer (flowos-ops#2882).
# Thin wrapper: the logic lives in size-guard.py. Forwards stdin and arguments;
# fail-open if python3 is unavailable.
dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/size-guard.py" "$@"
fi
exit 0
