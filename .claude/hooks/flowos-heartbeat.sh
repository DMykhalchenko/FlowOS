#!/usr/bin/env bash
# PostToolUse(*) hook — flowos-heartbeat. Thin wrapper: logic lives in flowos-heartbeat.py
# (single source of truth). Forwards stdin; fail-open if python3 is absent (a heartbeat miss
# must never block or stall a tool result).

dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/flowos-heartbeat.py"
fi
exit 0
