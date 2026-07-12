#!/usr/bin/env bash
# PostToolUse(Edit|Write) hook — diagram-remind. Thin wrapper: the logic lives in diagram-remind.py
# (single source of truth). Forwards stdin; fail-open if python3 is absent — a reminder must never
# block or stall a tool result.

dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/diagram-remind.py"
fi
exit 0
