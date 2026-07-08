#!/usr/bin/env bash
# UserPromptSubmit hook — surface the daemon context-index's most relevant sources for
# the prompt (#2249). Thin wrapper: logic lives in context-surface.py (single source of
# truth). Forwards stdin; fail-open if python3 is unavailable (a context aid must never
# block a prompt).

dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/context-surface.py"
fi
exit 0
