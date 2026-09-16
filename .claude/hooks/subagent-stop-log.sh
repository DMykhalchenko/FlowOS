#!/usr/bin/env bash
# SubagentStop hook — subagent-stop-log. Thin wrapper: logic lives in
# subagent-stop-log.py. Forwards stdin; fail-open if python3 is absent (a measurement
# hook must never block or stall a subagent's completion).

dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/subagent-stop-log.py"
fi
exit 0
