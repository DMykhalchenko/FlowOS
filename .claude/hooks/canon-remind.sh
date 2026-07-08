#!/usr/bin/env bash
# PostToolUse(Edit|Write|NotebookEdit) hook — canon-remind. Thin wrapper: logic lives in
# canon-remind.py (single source of truth). Forwards stdin; fail-open if python3 is absent
# (a reminder must never block or stall a tool result).

dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/canon-remind.py"
fi
exit 0
