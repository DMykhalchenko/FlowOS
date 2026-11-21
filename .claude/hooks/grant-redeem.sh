#!/usr/bin/env bash
# UserPromptSubmit — the owner's one-shot grant phrase, redeemed for this session
# (flowos-ops#2993/#2916, layer 3). Thin wrapper: the logic lives in grant-redeem.py. Forwards stdin;
# fail-open if python3 is unavailable.
dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/grant-redeem.py" "$@"
fi
exit 0
