#!/usr/bin/env bash
# PostToolUse(Read|Bash) hook — record that a canon path canon-remind pointed at was actually
# opened, so "does this hook help?" has a number behind it (flowos-ops#955). Writes to
# per-session state only and prints nothing: a PostToolUse hook's stdout never reaches the
# agent (#2545), so this is a measurement sink, read back with
#   python3 .claude/hooks/canon-remind.py --report [session-id]
# Thin wrapper: logic lives in canon-remind.py + hook_readback.py. Forwards stdin;
# fail-open if python3 is unavailable.

dir="$(dirname -- "$0")"

# Fast path: this fires on EVERY Read and EVERY Bash call, and most firings of canon-remind never happen in a
# given session at all. With no state directory there is nothing any read could mark, so
# skip the interpreter startup rather than pay it per call to record nothing.
state_dir="${TMPDIR:-/tmp}/flowos-canon-remind"
[ -d "$state_dir" ] || exit 0

if command -v python3 >/dev/null 2>&1; then
  # Fire-and-forget, same reasoning as context-surface-read.sh and flowos-heartbeat: this
  # runs on every Read and Bash call, and blocking on interpreter startup to record one measurement would
  # tax the hot path far more than the measurement is worth.
  payload="$(cat)"
  printf '%s' "$payload" | nohup python3 "$dir/canon-remind.py" --record-read \
    >/dev/null 2>&1 &
fi
exit 0
