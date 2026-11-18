#!/usr/bin/env bash
# PreToolUse(Edit|Write|NotebookEdit) hook — refuse to edit a repo file on a protected branch.
# Moves the lifecycle gate to the FIRST edit, so work begins only after
# `flowos issue start <N>` has created the branch. Escape hatch: FLOWOS_ALLOW_MAIN_EDIT=1.
#
# Thin wrapper: the logic lives in block-edit-on-main.py (single source of truth).
# Forwards stdin to it. Fail-open if python3 is unavailable — a guard must never wedge
# legitimate work.
#
# FlowOS#3043 / flowos-ops#734: this file used to hold the logic, once duplicated in a PowerShell twin (retired, #10778),
# and both copies resolved the repository from $CLAUDE_PROJECT_DIR — then SKIPPED every file
# outside it. A file in another repository was therefore not mis-judged but EXEMPT ENTIRELY,
# on any branch. In a session rooted here with flowos-ops as an additional working directory,
# every edit to a flowos-ops file was unguarded, which is half of how commit 681136c reached
# that repo's main on 2026-07-19 — minutes after this same guard correctly blocked an edit to
# a FlowOS file on main. One repo policed, the other invisible.
#
# The branch that matters for an edit belongs to the FILE being changed, not to the directory
# the session happens to be rooted at. (For a push it is the cwd — see block-push-main.)

dir="$(dirname -- "$0")"
if command -v python3 >/dev/null 2>&1; then
  exec python3 "$dir/block-edit-on-main.py"
fi
exit 0
