#!/usr/bin/env bash
# UserPromptSubmit hook — suggest a model-tier switch for mechanical/reasoning
# prompts (flowos-ops#846). Thin wrapper: logic lives in model-tier-suggest.py
# (single source of truth). Forwards stdin; fail-open if python3 is unavailable
# (a tiering nudge must never block a prompt).

dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/model-tier-suggest.py"
fi
exit 0
