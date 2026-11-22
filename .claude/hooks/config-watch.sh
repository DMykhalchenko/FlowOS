#!/usr/bin/env bash
# ConfigChange — a settings or skills file changed during the session (flowos-ops#3063). Thin wrapper: the logic
# lives in config-watch.py. Forwards stdin and its first argument; fail-open if python3 is unavailable.
dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/config-watch.py" "$@"
fi
exit 0
