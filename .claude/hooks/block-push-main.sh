#!/usr/bin/env bash

# On Windows, delegate to the PowerShell implementation when pwsh is available.
if command -v pwsh >/dev/null 2>&1; then
  exec pwsh -NoProfile -NonInteractive -File "$(dirname -- "$0")/block-push-main.ps1"
fi

set -euo pipefail

payload="$(cat)"

if command -v jq >/dev/null 2>&1; then
  cmd="$(printf '%s' "$payload" | jq -r '.tool_input.command // ""')"
else
  cmd="$(printf '%s' "$payload" | grep -oP '"command"\s*:\s*"\K[^"]*' || true)"
fi

if ! printf '%s' "$cmd" | grep -Eq '(^|[^[:alnum:]_])git[[:space:]]+push'; then
  exit 0
fi

protected_regex='^(main|master)$'

if printf '%s' "$cmd" | grep -Eq '(^|[[:space:]])\+?([^[:space:]]+:)?(main|master)([[:space:]]|$)'; then
  echo "BLOCKED: push to protected 'main' is forbidden by FlowOS." >&2
  exit 2
fi

if printf '%s' "$cmd" | grep -Eq '(^|[^[:alnum:]_])git[[:space:]]+push([[:space:]]*$|[[:space:]]+(origin|--[a-z-]+)[[:space:]]*$)'; then
  current_branch="$(git -C "${CLAUDE_PROJECT_DIR:-.}" rev-parse --abbrev-ref HEAD 2>/dev/null || echo '')"
  if printf '%s' "$current_branch" | grep -Eq "$protected_regex"; then
    echo "BLOCKED: current branch '$current_branch' is protected. Make a PR instead of a direct push." >&2
    exit 2
  fi
fi

exit 0