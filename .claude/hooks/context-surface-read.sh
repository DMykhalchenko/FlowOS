#!/usr/bin/env bash
# PostToolUse(Read) hook — record that a file the context-surface hook pointed at was
# actually opened, so "does this hook help?" has a number behind it (#3028). Writes to
# per-session state only and prints nothing: a PostToolUse hook's stdout never reaches
# the agent (#2545), so this is a measurement sink, read back with
#   python3 .claude/hooks/context-surface.py --report [session-id]
# Thin wrapper: logic lives in context-surface.py (single source of truth). Forwards
# stdin; fail-open if python3 is unavailable.

dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/context-surface.py" --record-read
fi
exit 0
