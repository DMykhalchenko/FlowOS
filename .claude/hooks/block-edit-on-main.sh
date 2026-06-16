#!/usr/bin/env bash

# PreToolUse hook for Edit|Write|NotebookEdit.
# Moves the lifecycle gate to the FIRST edit: blocks mutating a non-ignored repo file
# while HEAD is a protected branch (main/master), so work begins only after
# `flowos-github work start --issue <N>` has created the branch + work-context + commit
# template. The block message teaches the next step in place (the front of the funnel),
# instead of relying on the agent recalling AGENTS.md.
# Escape hatch: FLOWOS_ALLOW_MAIN_EDIT=1.

# On Windows (git-bash/MSYS) delegate to the PowerShell implementation; on Linux/macOS
# run the native bash path directly — this hook fires on every edit, so avoid paying
# pwsh startup on the hot path where bash is fully capable.
case "$(uname -s 2>/dev/null || echo unknown)" in
  MINGW*|MSYS*|CYGWIN*|*NT*)
    if command -v pwsh >/dev/null 2>&1; then
      exec pwsh -NoProfile -NonInteractive -File "$(dirname -- "$0")/block-edit-on-main.ps1"
    fi
    ;;
esac

set -euo pipefail

payload="$(cat)"

if command -v jq >/dev/null 2>&1; then
  path="$(printf '%s' "$payload" | jq -r '.tool_input.file_path // .tool_input.notebook_path // ""')"
else
  path="$(printf '%s' "$payload" | grep -oP '"(?:file_path|notebook_path)"\s*:\s*"\K[^"]*' | head -n1 || true)"
fi

# Not a file-mutating tool call (no path) — nothing to police.
[ -n "$path" ] || exit 0

project_dir="${CLAUDE_PROJECT_DIR:-.}"
repo_root="$(git -C "$project_dir" rev-parse --show-toplevel 2>/dev/null || echo '')"
[ -n "$repo_root" ] || exit 0

# Resolve to an absolute path (relative paths are taken against the repo root).
case "$path" in
  /*) abs="$path" ;;
  *)  abs="$repo_root/$path" ;;
esac

# Only police files that live inside this repository (never ~/.claude memory, /tmp, etc.).
case "$abs" in
  "$repo_root"/*) rel="${abs#"$repo_root"/}" ;;
  *) exit 0 ;;
esac

# Never police gitignored / tooling-scratch paths (.tmp/flowos/*, reports, etc.).
if git -C "$repo_root" check-ignore -q -- "$rel" 2>/dev/null; then
  exit 0
fi

current_branch="$(git -C "$repo_root" rev-parse --abbrev-ref HEAD 2>/dev/null || echo '')"

if printf '%s' "$current_branch" | grep -Eq '^(main|master)$'; then
  if [ "${FLOWOS_ALLOW_MAIN_EDIT:-0}" = "1" ]; then
    echo "FLOWOS_ALLOW_MAIN_EDIT=1 — allowing edit of '$rel' on protected branch '$current_branch'." >&2
    exit 0
  fi
  cat >&2 <<EOF
BLOCKED: refusing to edit repo file '$rel' on protected branch '$current_branch'.
Start work through the lifecycle first:
  flowos-github work start --issue <N>
It creates the branch, work-context, and commit template — then re-apply the edit.
(Deliberate one-off override: set FLOWOS_ALLOW_MAIN_EDIT=1.)
EOF
  exit 2
fi

# On a feature branch: soft-warn (non-blocking) when no work-context exists for it.
# Branch names end in the issue number (work start: <prefix>/<slug>-<N>); a branch with
# no trailing number is treated as manual and not warned, to avoid false positives.
issue_num="$(printf '%s' "$current_branch" | grep -oE '[0-9]+$' || true)"
if [ -n "$issue_num" ] && [ ! -f "$repo_root/.tmp/flowos/work-context/$issue_num.json" ]; then
  echo "NOTE: no work-context for issue #$issue_num (.tmp/flowos/work-context/$issue_num.json missing). If you skipped 'flowos-github work start', the commit/PR template may be unset." >&2
fi

exit 0
