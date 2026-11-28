#!/usr/bin/env bash
# PostToolUseFailure hook — disk-full-hint. Thin wrapper: logic lives in disk-full-hint.py.
# Forwards stdin; fail-open if python3 is absent.

dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/disk-full-hint.py"
fi
exit 0
