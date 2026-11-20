#!/usr/bin/env bash
# SessionStart — one line when /garden is due (flowos-ops#2883).
# Thin wrapper: the logic lives in garden-due.py. Forwards stdin and arguments;
# fail-open if python3 is unavailable.
dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/garden-due.py" "$@"
fi
exit 0
