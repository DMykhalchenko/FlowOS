#!/usr/bin/env bash
# PostToolUseFailure — a log of failed tool calls for the retro-improver (flowos-ops#3061). Thin wrapper: the logic lives in
# tool-failure-log.py. Fail-open if python3 is unavailable.
dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/tool-failure-log.py" "$@"
fi
exit 0
