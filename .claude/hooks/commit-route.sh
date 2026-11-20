#!/usr/bin/env bash
# PostToolUse(Bash) hook — commit-route (flowos-ops#2895). Thin wrapper: logic lives in commit-route.py.
# Forwards stdin and argv; fail-open if python3 is absent (a measurement hook must never stall a tool result).

dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/commit-route.py" "$@"
fi
exit 0
