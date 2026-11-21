#!/usr/bin/env bash
# PreToolUse(Bash) — an ssh to a FlowOS host needs a live grant for this session
# (flowos-ops#2993/#2916, layer 7). Thin wrapper: the logic lives in grant-check.py. Forwards stdin;
# fail-open if python3 is unavailable.
dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/grant-check.py" "$@"
fi
exit 0
