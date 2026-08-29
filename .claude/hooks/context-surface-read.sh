#!/usr/bin/env bash
# PostToolUse(Read|Bash) hook — record that a file the context-surface hook pointed at was
# actually opened, so "does this hook help?" has a number behind it (#3028). Writes to
# per-session state only and prints nothing: a PostToolUse hook's stdout never reaches
# the agent (#2545), so this is a measurement sink, read back with
#   python3 .claude/hooks/context-surface.py --report [session-id]
# Thin wrapper: logic lives in context-surface.py (single source of truth). Forwards
# stdin; fail-open if python3 is unavailable.

dir="$(dirname -- "$0")"

# Fast path: this fires on EVERY Read and EVERY Bash call, and after #3028 most sessions
# never emit a pointer at all. With no state directory there is nothing any read could
# mark, so skip the interpreter startup rather than pay it per call to record nothing.
state_dir="${TMPDIR:-/tmp}/flowos-context-surface"
[ -d "$state_dir" ] || exit 0

if command -v python3 >/dev/null 2>&1; then
  # Fire-and-forget, for the same reason flowos-heartbeat is: this runs on every Read and
  # every Bash call, and blocking on ~80ms of interpreter startup to record a measurement
  # would tax the hot path far more than the measurement is worth. Two racing can drop one mark
  # (last write wins); that is an acceptable loss for a hit-rate signal, and load_state
  # tolerates a torn file. stdin is consumed here and piped on, so the caller never
  # blocks on an unread pipe.
  payload="$(cat)"
  printf '%s' "$payload" | nohup python3 "$dir/context-surface.py" --record-read \
    >/dev/null 2>&1 &
fi
exit 0
