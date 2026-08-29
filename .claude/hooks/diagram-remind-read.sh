#!/usr/bin/env bash
# PostToolUse(Read|Bash) hook — record that a module diagram diagram-remind pointed at was
# actually opened (flowos-ops#955). Writes to per-session state only and prints nothing: a
# PostToolUse hook's stdout never reaches the agent (#2545). Read back with
#   python3 .claude/hooks/diagram-remind.py --report [session-id]
# Thin wrapper: logic lives in diagram-remind.py + hook_readback.py. Forwards stdin;
# fail-open if python3 is unavailable.

dir="$(dirname -- "$0")"

# Fast path: skip the interpreter startup when nothing has ever been surfaced this session.
state_dir="${TMPDIR:-/tmp}/flowos-diagram-remind"
[ -d "$state_dir" ] || exit 0

if command -v python3 >/dev/null 2>&1; then
  payload="$(cat)"
  printf '%s' "$payload" | nohup python3 "$dir/diagram-remind.py" --record-read \
    >/dev/null 2>&1 &
fi
exit 0
