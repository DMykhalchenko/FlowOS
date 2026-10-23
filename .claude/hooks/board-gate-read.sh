#!/usr/bin/env bash
# PostToolUse(Read|Bash) — record which boards this session opened (#8412). Synchronous, unlike the
# other *-read.sh sinks: the next call may be the Edit this state gates. The grep keeps the
# interpreter off every call that cannot concern a board.
dir="$(dirname -- "$0")"
payload="$(cat)"
case "$payload" in
*canvas* | *board-index* | *"нет доски"*) ;;
*) exit 0 ;;
esac
if command -v python3 >/dev/null 2>&1; then
  printf '%s' "$payload" | python3 "$dir/board-gate.py" --record-read >/dev/null 2>&1
fi
exit 0
