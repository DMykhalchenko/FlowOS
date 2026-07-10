#!/usr/bin/env bash
# Notification hook — thin wrapper: the logic lives in notify-attention.py (single
# source of truth, exponential-backoff suppression, #2328). Forwards stdin to it.
# Fail-open if python3 is unavailable — a notifier must never break or stall the session.

command -v flowos >/dev/null 2>&1 || exit 0

dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/notify-attention.py"
fi
exit 0
