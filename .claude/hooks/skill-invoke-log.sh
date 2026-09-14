#!/usr/bin/env bash
# PostToolUse(Skill) hook — skill-invoke-log. Thin wrapper: logic lives in
# skill-invoke-log.py. Forwards stdin; fail-open if python3 is absent (a measurement
# hook must never block or stall a tool result).

dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/skill-invoke-log.py"
fi
exit 0
