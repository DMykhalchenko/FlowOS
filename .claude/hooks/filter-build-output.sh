#!/usr/bin/env bash
# PreToolUse(Bash) hook — build-output filter.
# Thin wrapper: the logic lives in filter-build-output.py (single source of truth, shlex-based
# parsing). Forwards stdin to it. Fail-open if python3 is unavailable — this hook trims output and
# must never wedge a build.
#
# It must emit bash. An old delegation to a PowerShell twin (retired, #10778) handed bash a
# PowerShell pipeline on every Linux agent host — flowos-ops#1594.

dir="$(dirname -- "$0")"
logic="$dir/filter-build-output.py"

# Both conditions matter, and the FILE one is not paranoia: `python3 <missing-file>` exits 2, and a
# PreToolUse hook exiting 2 BLOCKS the tool call. A renamed or unreadable logic file would turn a hook
# whose whole contract is "never wedge a build" into a blanket block on every Bash command.
if command -v python3 >/dev/null 2>&1 && [ -r "$logic" ]; then
  exec python3 "$logic"
fi

# Nothing to run: emit "no change" rather than failing. Losing the filter costs context, nothing more.
echo '{}'
exit 0
