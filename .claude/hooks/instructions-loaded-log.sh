#!/usr/bin/env bash
# InstructionsLoaded hook — thin wrapper; the logic lives in instructions-loaded-log.py (single
# source of truth). Forwards stdin; fail-open if python3 is absent.

dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/instructions-loaded-log.py"
fi
exit 0
