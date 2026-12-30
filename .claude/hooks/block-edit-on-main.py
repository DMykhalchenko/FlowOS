#!/usr/bin/env python3
"""PreToolUse(Edit|Write|NotebookEdit) guard — refuse to edit a repo file on a protected branch.

#734. The previous version resolved the repository from `$CLAUDE_PROJECT_DIR` — the
SESSION's project — and then *skipped every file outside it*:

    case "$abs" in
      "$repo_root"/*) rel="${abs#"$repo_root"/}" ;;
      *) exit 0 ;;                # ← everything outside the session's repo

So a file in another repository was not mis-judged, it was **exempt entirely**. In a
session rooted at FlowOS with flowos-ops as an additional working directory, every
edit to a flowos-ops file was unguarded on any branch. That is how a commit came to
be written on this repo's `main` on 2026-07-19, minutes after the same guard
correctly blocked an edit to a FlowOS file on main — one repo policed, the other
invisible.

The rule now: resolve the repository from **the edited file's own path**. For an edit
that is the right question — the branch that matters is the one belonging to the file
being changed, not the one belonging to the directory the session happens to be
rooted at. (For a *push* the right question is the cwd, which is what block-push-main
uses; conflating the two is how one lookup came to serve both cases badly.)
"""

import json
import os
import re
import subprocess
import sys

PROTECTED = {"main", "master"}


def repo_root_for(path):
    """The git toplevel containing `path`, walking up from the file itself."""
    start = os.path.dirname(path) if not os.path.isdir(path) else path
    while start and os.path.isdir(start) is False:
        start = os.path.dirname(start)
    try:
        out = subprocess.run(
            ["git", "-C", start or ".", "rev-parse", "--show-toplevel"],
            capture_output=True,
            text=True,
            timeout=5,
        )
        return out.stdout.strip() if out.returncode == 0 else ""
    except Exception:
        return ""


def current_branch(repo_root):
    try:
        out = subprocess.run(
            ["git", "-C", repo_root, "rev-parse", "--abbrev-ref", "HEAD"],
            capture_output=True,
            text=True,
            timeout=5,
        )
        return out.stdout.strip() if out.returncode == 0 else ""
    except Exception:
        return ""


def is_ignored(repo_root, rel):
    """Never police gitignored / tooling-scratch paths (.tmp/flowos/*, reports, ...)."""
    try:
        out = subprocess.run(
            ["git", "-C", repo_root, "check-ignore", "-q", "--", rel],
            capture_output=True,
            timeout=5,
        )
        return out.returncode == 0
    except Exception:
        return False


def context_path(session_id=""):
    """This session's work context, picked as the CLI and the git hooks pick it (flowos-ops#3482, #3484).

    A session with a chat name of its own has `context-<name>.json`, whether or not that file exists yet; the
    host identity, a terminal and a session with no record have `context.json`.
    """
    home = os.path.expanduser("~")
    data = os.path.join(
        os.environ.get("XDG_DATA_HOME") or os.path.join(home, ".local", "share"),
        "flowos-ops",
    )

    def read(path, key):
        try:
            with open(path, encoding="utf-8") as fh:
                return (json.load(fh).get(key) or "").lower()
        except Exception:
            return ""

    session = session_id or os.environ.get("CLAUDE_CODE_SESSION_ID") or "none"
    name = read(os.path.join(data, "session-names", session + ".json"), "name")
    host = read(
        os.path.join(home, ".config", "flowos-ops", "config.json"), "displayName"
    )
    if name and name != host:
        safe = "".join(c if c.isalnum() or c in "-_" else "-" for c in name)
        return os.path.join(data, f"context-{safe}.json")
    return os.path.join(data, "context.json")


def decide(path, cwd, session_id=""):
    """(exit_code, message). Exit 2 blocks; 0 allows, optionally with a note."""
    if not path:
        return 0, ""

    abs_path = path if os.path.isabs(path) else os.path.join(cwd or ".", path)
    repo_root = repo_root_for(abs_path)
    if not repo_root:
        return 0, ""  # not inside any repository — ~/.claude memory, /tmp, etc.

    rel = os.path.relpath(abs_path, repo_root)
    if rel.startswith(".."):
        return 0, ""
    if is_ignored(repo_root, rel):
        return 0, ""

    branch = current_branch(repo_root)
    if branch in PROTECTED:
        if os.environ.get("FLOWOS_ALLOW_MAIN_EDIT") == "1":
            return (
                0,
                f"FLOWOS_ALLOW_MAIN_EDIT=1 — allowing edit of '{rel}' on protected branch '{branch}'.",
            )
        return 2, (
            f"BLOCKED: refusing to edit '{rel}' on protected branch '{branch}'"
            f" (repo: {repo_root}).\n"
            "Start work through the lifecycle first:\n"
            "  flowos issue start <N>\n"
            "It creates the branch and records the work context — then re-apply the edit.\n"
            "(Deliberate one-off override: set FLOWOS_ALLOW_MAIN_EDIT=1.)"
        )

    # On a feature branch: soft-warn when the work context points somewhere else.
    # FlowOS#3034: this used to look for `.tmp/flowos/work-context/<N>.json`, which nothing
    # has written since the `flowos-github` tooling was removed in June — so the note fired on
    # every edit, including right after a successful `flowos issue start`. A warning that
    # always fires is one nobody reads.
    issue = re.search(r"(\d+)$", branch)
    if issue:
        ctx = context_path(session_id)
        if not os.path.exists(ctx):
            return (
                0,
                f"NOTE: no work context recorded ({ctx} missing). If you skipped 'flowos issue start', the commit/PR template may be unset.",
            )
        try:
            with open(ctx, encoding="utf-8") as fh:
                ctx_issue = (json.load(fh) or {}).get("issueNumber")
            if ctx_issue and str(ctx_issue) != issue.group(1):
                return 0, (
                    f"NOTE: work context points at issue #{ctx_issue}, but this branch is for"
                    f" #{issue.group(1)}. Commands that read it (pr open, pipeline run) will act on"
                    f" #{ctx_issue} — run 'flowos issue start {issue.group(1)}' to correct it."
                )
        except Exception:
            pass

    return 0, ""


def main():
    try:
        payload = json.loads(sys.stdin.read())
    except Exception:
        return 0  # fail open — a guard must never wedge legitimate work

    tool_input = payload.get("tool_input") or {}
    path = tool_input.get("file_path") or tool_input.get("notebook_path") or ""
    cwd = payload.get("cwd") or os.getcwd()

    code, message = decide(path, cwd, payload.get("session_id") or "")
    if message:
        print(message, file=sys.stderr)
    return code


if __name__ == "__main__":
    sys.exit(main())
