#!/usr/bin/env bash
# PostToolUse(Edit|Write) hook — suite-reach. Thin wrapper: logic lives in suite-reach.py (single
# source of truth, so there is no parity to drift). Forwards stdin; fail-open if python3 is absent —
# a hint must never block or stall a tool result.
command -v python3 >/dev/null 2>&1 || exit 0
exec python3 "$(dirname "$0")/suite-reach.py"
