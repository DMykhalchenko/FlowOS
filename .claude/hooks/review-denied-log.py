#!/usr/bin/env python3
# SPDX-License-Identifier: Apache-2.0
"""PermissionDenied — remember that this session's review of a PR was refused by the auto-mode classifier (flowos-ops#3151).

The prompt line «review waiting on you … review it this turn» (`pending_reviews.py`) repeated on every prompt for a PR whose `flowos pr review` the
classifier refused («Destructive or Unwanted Actions»): the agent could neither obey it nor silence it. This hook is the half that knows. It fires only
when the AUTO-MODE CLASSIFIER denies a call (not for a `deny` rule, a PreToolUse hook or a dialog the user declined — code.claude.com/docs/en/hooks.md),
and when that call is `flowos pr review <N>` / `gh pr review <N>` it appends one row to `$TMPDIR/flowos-reviews/denied.jsonl`: the repo (from `--repo`,
else the working directory's `origin`), the number, the classifier's reason and 8 characters of the session. `pending_reviews.py` then says it once, with
the reason and who can unblock it, and stays quiet for that PR for the rest of the session.

Writes only, prints nothing, fail-open. Any other denied call writes nothing.
"""

import json
import os
import re
import subprocess
import sys
import time
from pathlib import Path

REVIEW_RE = re.compile(r"(?:^|[\s;&|(])(?:flowos|gh)\s+pr\s+review\s+(\d+)")
REPO_RE = re.compile(r"--repo[=\s]+([\w.-]+/[\w.-]+)")
REMOTE_RE = re.compile(r"github\.com[:/]([\w.-]+/[\w.-]+?)(?:\.git)?\s*$")


def denied_path():
    base = Path(os.environ.get("TMPDIR") or "/tmp") / "flowos-reviews"
    base.mkdir(mode=0o700, exist_ok=True)
    return base / "denied.jsonl"


def repo_of(command, cwd):
    m = REPO_RE.search(command)
    if m:
        return m.group(1)
    try:
        res = subprocess.run(
            ["git", "-C", cwd or ".", "remote", "get-url", "origin"],
            capture_output=True,
            text=True,
            timeout=3,
        )
        m = REMOTE_RE.search(res.stdout.strip())
        return m.group(1) if m else None
    except Exception:
        return None


def row_for(payload):
    """The row to remember for a denied call, or None when the call is not a PR review."""
    if payload.get("tool_name") != "Bash":
        return None
    command = (payload.get("tool_input") or {}).get("command")
    if not isinstance(command, str):
        return None
    m = REVIEW_RE.search(command)
    if not m:
        return None
    return {
        "at": int(time.time()),
        "session": str(payload.get("session_id") or "")[:8],
        "repo": repo_of(command, str(payload.get("cwd") or "")),
        "pr": int(m.group(1)),
        "reason": " ".join(str(payload.get("reason") or "").split())[:200],
    }


def main():
    try:
        payload = json.load(sys.stdin)
        if not isinstance(payload, dict):
            return 0
        row = row_for(payload)
        if row is not None:
            with open(denied_path(), "a", encoding="utf-8") as fh:
                fh.write(json.dumps(row, ensure_ascii=False) + "\n")
    except Exception:
        return 0
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except SystemExit:
        raise
    except BaseException:
        sys.exit(0)
