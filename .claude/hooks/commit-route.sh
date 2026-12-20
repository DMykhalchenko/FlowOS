#!/usr/bin/env bash
# PostToolUse(Bash) hook — commit-route (flowos-ops#2895). Thin wrapper: logic lives in commit-route.py.
# Wired with no `if` and not `async`: in that shape it recorded nothing in a live session (cause not isolated), so
# the wrapper filters instead — no Python starts for a command that never says «commit».
# Forwards stdin and argv; fail-open if python3 is absent (a measurement hook must never stall a tool result).

dir="$(dirname -- "$0")"
command -v python3 >/dev/null 2>&1 || exit 0
if [ "$#" -gt 0 ]; then
  exec python3 "$dir/commit-route.py" "$@"
fi
payload="$(cat)"
case "$payload" in
*commit*) printf '%s' "$payload" | python3 "$dir/commit-route.py" ;;
esac
exit 0
