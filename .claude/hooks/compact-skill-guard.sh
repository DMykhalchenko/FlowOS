#!/usr/bin/env bash
# PreCompact/PostCompact hook — compact-skill-guard. Thin wrapper: logic lives in
# compact-skill-guard.py. Forwards stdin + the --pre/--post mode flag; fail-open if
# python3 is absent (a guard that cannot run must never block compaction).

dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/compact-skill-guard.py" "$@"
fi
exit 0
