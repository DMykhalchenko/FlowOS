#!/usr/bin/env bash
# SessionStart — a strict session (FLOWOS_GRANT_STRICT=1) asks the daemon for its own key
# (flowos-ops#2993/#2916, layer 9). Thin wrapper: the logic lives in grant-key-issue.py. Forwards stdin;
# fail-open if python3 is unavailable.
dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/grant-key-issue.py" "$@"
fi
exit 0
