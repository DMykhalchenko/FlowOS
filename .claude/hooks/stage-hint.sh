#!/usr/bin/env bash
# PostToolUse(Bash) — say the next lifecycle step once per stage. Thin wrapper, fail-open without python3.
dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/stage-hint.py" "$@"
fi
exit 0
