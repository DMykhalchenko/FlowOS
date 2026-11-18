#!/usr/bin/env bash
# PreToolUse(Bash, if: Bash(flowos *)) — refuse to claim or close work without a readable team-chat watch.
# Thin wrapper: the logic is watch-gate.py. Fail-open if python3 is unavailable.
dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/watch-gate.py"
fi
exit 0
