#!/usr/bin/env bash
# SessionStart(clear|compact) / PostToolUse(Bash) / the agent's own `write` — the clear hand-off
# (flowos-ops#2873). Thin wrapper: the logic lives in handoff.py. Forwards stdin and arguments;
# fail-open if python3 is unavailable.
dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/handoff.py" "$@"
fi
exit 0
