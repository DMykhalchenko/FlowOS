#!/usr/bin/env bash
# Stop / PreCompact / SessionEnd / PostToolUse — the retrospective nudge (flowos-ops#2874).
# Thin wrapper: the logic lives in retro-nudge.py. Forwards stdin and its first argument;
# fail-open if python3 is unavailable.
dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/retro-nudge.py" "$@"
fi
exit 0
