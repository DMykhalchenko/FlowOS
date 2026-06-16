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

protected_regex='^(main|master)$'

# Inspect each shell segment separately so that `git push` and branch names that appear
# only as DATA — e.g. inside a commit message: git commit -m "...git push...main..." — are
# not mistaken for a real push. Split on shell command separators; a segment counts as a
# push only when it STARTS with `git push`, and the refspec/branch checks then look at that
# segment alone, never the whole command line.
# Limitation: a separator inside a quoted string is still split; acceptable for a guard.
segments="$(printf '%s' "$cmd" | sed -E 's/&&|\|\|/\n/g; s/[;|&]/\n/g')"

while IFS= read -r segment; do
  segment="${segment#"${segment%%[![:space:]]*}"}"  # trim leading whitespace

  printf '%s' "$segment" | grep -Eq '^git[[:space:]]+push([[:space:]]|$)' || continue

  # Explicit refspec targeting main/master (e.g. "git push origin main", "... +HEAD:main").
  if printf '%s' "$segment" | grep -Eq '(^|[[:space:]])\+?([^[:space:]]+:)?(main|master)([[:space:]]|$)'; then
    echo "BLOCKED: push to protected 'main' is forbidden by FlowOS." >&2
    exit 2
  fi

  # Bare "git push" / "git push origin" while the current branch is main/master.
  if printf '%s' "$segment" | grep -Eq '^git[[:space:]]+push([[:space:]]*$|[[:space:]]+(origin|--[a-z-]+)[[:space:]]*$)'; then
    current_branch="$(git -C "${CLAUDE_PROJECT_DIR:-.}" rev-parse --abbrev-ref HEAD 2>/dev/null || echo '')"
    if printf '%s' "$current_branch" | grep -Eq "$protected_regex"; then
      echo "BLOCKED: current branch '$current_branch' is protected. Make a PR instead of a direct push." >&2
      exit 2
    fi
  fi
done <<< "$segments"

exit 0