#!/usr/bin/env bash

# On Windows, delegate to the PowerShell implementation when pwsh is available.
if command -v pwsh >/dev/null 2>&1; then
  exec pwsh -NoProfile -NonInteractive -File "$(dirname -- "$0")/filter-build-output.ps1"
fi

# PreToolUse(Bash) hook: trims the bulk of MSBuild/dotnet build output before it
# reaches the model's context. It rewrites a known-verbose build/test command to
# pipe through a noise filter, dropping only the per-project "Project -> .../X.dll"
# success lines (and restore chatter) while keeping every warning, error, test
# result, and summary. The original exit code is preserved via PIPESTATUS, so a
# failing build is never masked. Set FLOWOS_BUILD_FILTER=off to disable.

set -euo pipefail

payload="$(cat)"

extract_command() {
  if command -v jq >/dev/null 2>&1; then
    printf '%s' "$payload" | jq -r '.tool_input.command // ""'
  elif command -v python3 >/dev/null 2>&1; then
    printf '%s' "$payload" | python3 -c 'import json,sys; print(json.load(sys.stdin).get("tool_input",{}).get("command",""))'
  else
    printf '%s' "$payload" | grep -oP '"command"\s*:\s*"\K(\\.|[^"\\])*' | head -1 || true
  fi
}

cmd="$(extract_command)"

# Disabled by env override.
if [ "${FLOWOS_BUILD_FILTER:-on}" = "off" ]; then
  echo '{}'
  exit 0
fi

# Only target known-verbose build/test commands.
case "$cmd" in
*"dotnet build"* | *"dotnet test"* | *"dev.ps1 fast"* | *"dev.ps1 ci"* | *"dev.ps1 coverage"* | *"dev.ps1 integration"*) ;;
*)
  echo '{}'
  exit 0
  ;;
esac

# Leave commands that already pipe, redirect, or chain alone — rewriting them is unsafe.
case "$cmd" in
*"|"* | *">"* | *"&&"* | *";"*)
  echo '{}'
  exit 0
  ;;
esac

# Drop only provably-noise lines; keep warnings, errors, summaries, and everything else.
noise='^[[:space:]]+[^[:space:]].*[[:space:]]->[[:space:]].*\.(dll|exe)$|^[[:space:]]+Determining projects to restore|^[[:space:]]+All projects are up-to-date for restore'
filtered="{ ${cmd} ; } 2>&1 | grep -Ev '${noise}' ; exit \${PIPESTATUS[0]}"

emit() {
  if command -v jq >/dev/null 2>&1; then
    jq -nc --arg c "$1" '{hookSpecificOutput:{hookEventName:"PreToolUse",permissionDecision:"allow",updatedInput:{command:$c}}}'
  elif command -v python3 >/dev/null 2>&1; then
    python3 -c 'import json,sys; print(json.dumps({"hookSpecificOutput":{"hookEventName":"PreToolUse","permissionDecision":"allow","updatedInput":{"command":sys.argv[1]}}}))' "$1"
  else
    # Cannot safely build JSON without a tool — run the command unmodified.
    echo '{}'
  fi
}

emit "$filtered"
exit 0
