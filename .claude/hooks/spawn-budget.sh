#!/usr/bin/env bash
# PreToolUse(Agent) — a budget on subagent spawns (flowos-ops#3061). Thin wrapper: the logic lives in spawn-budget.py.
# Forwards stdin and its first argument; fail-open if python3 is unavailable.
dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/spawn-budget.py" "$@"
fi
exit 0
