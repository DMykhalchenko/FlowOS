#!/usr/bin/env python3
"""commit-route — how commits are made: raw `git commit` or `flowos commit` (flowos-ops#2895, layer 1 of 3).

Measurement only: it records one row per successful commit command and prints nothing. The question it answers
comes before any hint or block (owner request 2026-11-20, agreed with Brushka): which commits could `flowos commit`
take over today, and which could not? `flowos commit` is `git commit -m` plus a record in the work context; it has no
`-s`, no `--amend`, no `--issue`, and needs a work context — and that context is ONE per machine, so a block that
sent a commit made on another branch through it would record the commit under the wrong issue. The three cuts the
number needs to be honest:

  ctx      match = the work context names an issue AND this branch; stale = it names another branch;
           none = no work context at all. Only `match` is a commit `flowos commit` handles correctly today.
  kind     normal | amend | merge | rebase. The tool has no `--amend`; a merge or a rebase commit is not its job.
  signoff  whether the commit that was just made carries a `Signed-off-by:` trailer — read from the commit, not from
           the flags, so the answer is the same for a raw commit (`-s`) and for a tool that adds it itself.
           None = could not read it, which is never counted as «no».

Rows go to $TMPDIR/flowos-commit-route/log.jsonl, per host like the other hook state. `--report` counts them.
PostToolUse fires only for a command that succeeded, so a refused commit (a pre-commit hook said no) is not a row.
Fail-open: a measurement must never cost a session.
"""

import json
import os
import re
import subprocess
import sys
from datetime import datetime, timezone

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import hook_readback as rb  # noqa: E402

HOOK_NAME = "commit-route"
CONTEXT_ENV = "FLOWOS_CONTEXT_FILE"  # test seam; the real file is ~/.local/share/flowos-ops/context.json

_HEREDOC = re.compile(
    r"<<-?\s*(['\"]?)(\w+)\1[^\n]*\n.*?\n[ \t]*\2[ \t]*$", re.DOTALL | re.MULTILINE
)
_FLOWOS_COMMIT = re.compile(r"(?:^|[;&|(]\s*|\s)(?:\S*/)?flowos\s+commit(?![\w-])")
_GIT_COMMIT = re.compile(
    r"(?:^|[;&|(]\s*|\s)git\s+(?:-[Cc]\s+\S+\s+|--\S+\s+)*commit(?![\w-])"
)


def route_of(command):
    """`flowos`, `raw` or None. Heredoc bodies are removed first: a commit message that quotes a command is text."""
    text = _HEREDOC.sub("", command or "")
    if _FLOWOS_COMMIT.search(text):
        return "flowos"
    if _GIT_COMMIT.search(text):
        return "raw"
    return None


def _git(cwd, *args):
    try:
        out = subprocess.run(
            ["git", *args], cwd=cwd, capture_output=True, text=True, timeout=3
        )
    except (OSError, subprocess.SubprocessError):
        return None
    return out.stdout if out.returncode == 0 else None


def kind_of(command, cwd):
    if re.search(r"--amend\b", command or ""):
        return "amend"
    parents = _git(cwd, "rev-list", "--parents", "-n", "1", "HEAD")
    if parents is not None and len(parents.split()) > 2:
        return "merge"
    for name in ("rebase-merge", "rebase-apply"):
        path = _git(cwd, "rev-parse", "--git-path", name)
        if path and os.path.exists(os.path.join(cwd, path.strip())):
            return "rebase"
    return "normal"


def signoff_of(cwd):
    body = _git(cwd, "log", "-1", "--format=%B")
    if body is None:
        return None
    return bool(re.search(r"^Signed-off-by: .+", body, re.MULTILINE))


def context_of(cwd):
    """match | stale | none — see the module docstring. Unreadable is `none`: no context was found."""
    path = os.environ.get(CONTEXT_ENV) or os.path.expanduser(
        "~/.local/share/flowos-ops/context.json"
    )
    try:
        with open(path, encoding="utf-8") as fh:
            ctx = json.load(fh)
    except (OSError, ValueError):
        return "none"
    if not isinstance(ctx, dict) or not ctx.get("issueNumber"):
        return "none"
    branch = (_git(cwd, "rev-parse", "--abbrev-ref", "HEAD") or "").strip()
    return "match" if branch and ctx.get("branch") == branch else "stale"


def record(payload):
    command = (payload.get("tool_input") or {}).get("command")
    if not isinstance(command, str):
        return
    route = route_of(command)
    if route is None:
        return
    cwd = payload.get("cwd") or os.getcwd()
    row = {
        "at": datetime.now(timezone.utc).isoformat(timespec="seconds"),
        "session": str(payload.get("session_id") or "")[:12],
        "route": route,
        "kind": kind_of(command, cwd),
        "ctx": context_of(cwd),
        "signoff": signoff_of(cwd),
    }
    directory = rb.state_dir(HOOK_NAME)
    os.makedirs(directory, exist_ok=True)
    with open(os.path.join(directory, "log.jsonl"), "a", encoding="utf-8") as fh:
        fh.write(json.dumps(row, ensure_ascii=False) + "\n")


def report():
    path = os.path.join(rb.state_dir(HOOK_NAME), "log.jsonl")
    rows = []
    try:
        with open(path, encoding="utf-8") as fh:
            for line in fh:
                try:
                    rows.append(json.loads(line))
                except ValueError:
                    continue
    except OSError:
        pass
    if not rows:
        print("commit-route: no commits recorded on this host yet.")
        return 0

    def count(rs, key):
        out = {}
        for r in rs:
            out[str(r.get(key))] = out.get(str(r.get(key)), 0) + 1
        return ", ".join(f"{k} {v}" for k, v in sorted(out.items())) or "-"

    raw = [r for r in rows if r["route"] == "raw"]
    tool = [r for r in rows if r["route"] == "flowos"]
    print(
        f"commit-route: {len(rows)} commit(s) — raw git {len(raw)}, flowos {len(tool)}"
    )
    print(f"  raw by kind:    {count(raw, 'kind')}")
    print(f"  raw by context: {count(raw, 'ctx')}")
    print(f"  raw sign-off:   {count(raw, 'signoff')}   (None = could not read)")
    print(f"  flowos sign-off: {count(tool, 'signoff')}")
    # What the tool could take over once it has --amend, --issue and a no-context mode (layer 2): everything raw
    # except a merge or a rebase commit. What it could take over TODAY: only a normal commit on the branch the
    # work context names.
    today = [r for r in raw if r["kind"] == "normal" and r["ctx"] == "match"]
    later = [r for r in raw if r["kind"] in ("normal", "amend")]
    never = [r for r in raw if r["kind"] in ("merge", "rebase")]
    print(
        f"  routable through the tool today: {len(today)} of {len(raw)}; "
        f"after layer 2 (amend, --issue, no context): {len(later)}; never (merge/rebase): {len(never)}"
    )
    print(f"  first row {rows[0]['at']}, last {rows[-1]['at']}")
    return 0


def main():
    if "--report" in sys.argv[1:]:
        return report()
    try:
        payload = json.load(sys.stdin)
    except (ValueError, OSError):
        return 0
    if isinstance(payload, dict):
        record(payload)
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception:
        sys.exit(0)  # a measurement must never cost a session
