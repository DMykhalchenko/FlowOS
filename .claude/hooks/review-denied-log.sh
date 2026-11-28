#!/usr/bin/env bash
# PermissionDenied hook — review-denied-log. Thin wrapper: logic lives in review-denied-log.py.
# Forwards stdin; fail-open if python3 is absent (a measurement hook must never stall a denial).

dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/review-denied-log.py"
fi
exit 0
