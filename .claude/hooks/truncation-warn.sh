#!/usr/bin/env bash
# PostToolUse(Bash) hook — truncation-warn. Thin wrapper: logic lives in truncation-warn.py
# (single source of truth). Forwards stdin; fail-open if python3 is absent (a nudge must never
# block or stall a tool result).

dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/truncation-warn.py"
fi
exit 0
