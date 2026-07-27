#!/usr/bin/env bash
# PostToolUse(Bash) hook — clear-remind. Thin wrapper: logic lives in clear-remind.py
# (single source of truth). Forwards stdin; fail-open if python3 is absent (a nudge must
# never block or stall a tool result).

dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/clear-remind.py"
fi
exit 0
