#!/usr/bin/env bash
# SessionEnd / SessionStart — the retro-improver launcher and its pointer (flowos-ops#2876).
# Thin wrapper: the logic lives in retro-improve.py. Forwards stdin and arguments;
# fail-open if python3 is unavailable.
dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/retro-improve.py" "$@"
fi
exit 0
