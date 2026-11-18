#!/usr/bin/env bash
# PreToolUse(Bash) hook — refuse a direct push to a protected branch.
# Thin wrapper: the logic lives in block-push-main.py (single source of truth).
# Forwards stdin to it. Fail-open if python3 is unavailable — a guard must never
# wedge legitimate work.
#
# FlowOS#3040: this file used to hold the logic itself, once duplicated in a PowerShell twin (retired, #10778), and
# both copies missed `git push -u origin HEAD` and resolved the branch from the
# session's project rather than from the repo being pushed. A real push to flowos-ops
# main went through — no PR, no CI, zero checks on that sha. Two files carrying the
# same rules is how a guard drifts from what it claims to guard, which is why this
# now follows flowos-first-guard's shape: one tested core, two thin wrappers.

dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/block-push-main.py"
fi
exit 0
