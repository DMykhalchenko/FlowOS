#!/usr/bin/env bash

# PreToolUse hook for Edit|Write|NotebookEdit.
# Moves the lifecycle gate to the FIRST edit: blocks mutating a non-ignored repo file
# while HEAD is a protected branch (main/master), so work begins only after
# `flowos issue start <N>` has created the branch and work-context.
# The block message teaches the next step in place (the front of the funnel),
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
  flowos issue start <N>
It creates the branch, work-context, and sets the active context — then re-apply the edit.
(Deliberate one-off override: set FLOWOS_ALLOW_MAIN_EDIT=1.)
EOF
  exit 2
fi

# On a feature branch: soft-warn (non-blocking) about the work context.
# Branch names end in the issue number (work start: <prefix>/<slug>-<N>); a branch with
# no trailing number is treated as manual and not warned, to avoid false positives.
#
# FlowOS#3034: this used to look for `.tmp/flowos/work-context/<N>.json`, which nothing writes any
# more — so the note fired on EVERY edit on a numbered branch, including right after a successful
# `flowos issue start`, telling you that you had probably skipped it. A warning that always fires is
# one nobody reads.
#
# flowos-ops#714: that path is not, as this comment first claimed, one that "has never existed".
# `flowos-github work start --issue <N>` wrote it, and commit 4681d0e8 ("migrate to flowos CLI global
# tool", #1509) deleted the writer while RENAMING every reference to it — the command name was updated
# in this hook and in the docs, the path was not. So hosts that ran the old tooling still carry a
# directory of stale files and hosts that never did have none, which is why "the directory exists" was
# a coin-flip per machine and survived a casual look. Worth stating precisely: a wrong cause in a
# comment is worse than no comment, because the next reader stops looking. The real store is a single
# CLI-local file holding ONE context,
# so the useful question is not "does a file exist" but "does the context still point at THIS
# branch's issue" — the divergence behind flowos-ops#689/#696, where a stale context made
# `pipeline run` build a merged branch and `pr open` title a PR for finished work.
issue_num="$(printf '%s' "$current_branch" | grep -oE '[0-9]+$' || true)"
ctx_file="${XDG_DATA_HOME:-$HOME/.local/share}/flowos-ops/context.json"
if [ -n "$issue_num" ]; then
  if [ ! -f "$ctx_file" ]; then
    echo "NOTE: no work context recorded ($ctx_file missing). If you skipped 'flowos issue start', the commit/PR template may be unset." >&2
  else
    ctx_issue="$(grep -oE '"issueNumber"[[:space:]]*:[[:space:]]*[0-9]+' "$ctx_file" | grep -oE '[0-9]+' | tail -1 || true)"
    if [ -n "$ctx_issue" ] && [ "$ctx_issue" != "$issue_num" ]; then
      echo "NOTE: work context points at issue #$ctx_issue, but this branch is for #$issue_num. Commands that read it (pr open, pipeline run) will act on #$ctx_issue — run 'flowos issue start $issue_num' to correct it." >&2
    fi
  fi
fi

exit 0
