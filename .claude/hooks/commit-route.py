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

Rows go to $XDG_STATE_HOME (else ~/.local/state)/flowos-commit-route/log.jsonl, per host; `--report` counts them.
Not $TMPDIR like the other hook state: the measurement needs a week of rows and /tmp is emptied at every boot.
PostToolUse fires only for a command that succeeded, so a refused commit (a pre-commit hook said no) is not a row.
Fail-open: a measurement must never cost a session.
"""

import json
import os
import re
import subprocess
import sys
from datetime import datetime, timezone

HOOK_NAME = "commit-route"
CONTEXT_ENV = "FLOWOS_CONTEXT_FILE"  # test seam; the real file is ~/.local/share/flowos-ops/context.json
LOG_DIR_ENV = "FLOWOS_COMMIT_ROUTE_DIR"  # test seam


def log_dir():
    base = os.environ.get("XDG_STATE_HOME") or os.path.join(
        os.path.expanduser("~"), ".local", "state"
    )
    return os.environ.get(LOG_DIR_ENV) or os.path.join(base, f"flowos-{HOOK_NAME}")


_HEREDOC = re.compile(
    r"<<-?\s*(['\"]?)(\w+)\1[^\n]*\n.*?\n[ \t]*\2[ \t]*$", re.DOTALL | re.MULTILINE
)
_FLOWOS_COMMIT = re.compile(r"(?:^|[;&|(]\s*|\s)(?:\S*/)?flowos\s+commit(?![\w-])")
_GIT_COMMIT = re.compile(
    r"(?:^|[;&|(]\s*|\s)git\s+(?:-[Cc]\s+\S+\s+|--\S+\s+)*commit(?![\w-])"
)


def stripped(command):
    """The command without heredoc bodies: a commit message that quotes a command is text, in every cut below."""
    return _HEREDOC.sub("", command or "")


# `git commit --dry-run` and `--help` exit 0 and make no commit; recording them would read the PREVIOUS commit's
# sign-off as this one's (QA's review of #11038).
_NO_COMMIT = re.compile(r"(?:^|\s)(?:--dry-run|--help|-h)(?=\s|$)")


def route_of(command):
    """`flowos`, `raw` or None."""
    text = stripped(command)
    for segment in re.split(r"&&|\|\||;|\n|\|", text):
        if _NO_COMMIT.search(segment) and (
            _FLOWOS_COMMIT.search(segment) or _GIT_COMMIT.search(segment)
        ):
            continue
        if _FLOWOS_COMMIT.search(segment):
            return "flowos"
        if _GIT_COMMIT.search(segment):
            return "raw"
    return None


_CD = re.compile(r"""(?:^|[;&|(]\s*|\n\s*)cd\s+(?P<dir>"[^"]+"|'[^']+'|[^\s;&|]+)""")


def effective_cwd(command, payload_cwd):
    """(directory, how) the commit ran in. A command that `cd`s first commits in THAT directory, and the payload's cwd may
    be the one the session started in: the last `cd` before the commit wins when it resolves to a directory. `cd` is
    unresolvable (a variable, a missing directory) -> ("", "unknown"): no claim, so sign-off and context read None
    rather than the sign-off of a different repository (QA's review of #11038)."""
    base = payload_cwd or os.getcwd()
    text = stripped(command)
    found = None
    for m in _CD.finditer(text):
        found = m.group("dir").strip("\"'")
    if found is None:
        return base, "payload"
    if "$" in found or "`" in found:
        return "", "unknown"
    target = os.path.normpath(os.path.join(base, os.path.expanduser(found)))
    return (target, "cd") if os.path.isdir(target) else ("", "unknown")


def _git(cwd, *args):
    try:
        out = subprocess.run(
            ["git", *args], cwd=cwd, capture_output=True, text=True, timeout=3
        )
    except (OSError, subprocess.SubprocessError):
        return None
    return out.stdout if out.returncode == 0 else None


_QUOTED = re.compile(r"\"[^\"]*\"|'[^']*'")


def is_amend(command):
    """`--amend` as a flag of the command: not inside a quoted message, not inside a heredoc body."""
    return bool(
        re.search(r"(?:^|\s)--amend(?=\s|$)", _QUOTED.sub('""', stripped(command)))
    )


def kind_of(command, cwd):
    if is_amend(command):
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


def context_of(cwd, session_id=""):
    """match | stale | none — see the module docstring. Unreadable is `none`: no context was found."""
    path = os.environ.get(CONTEXT_ENV) or context_path(session_id)
    try:
        with open(path, encoding="utf-8") as fh:
            ctx = json.load(fh)
    except (OSError, ValueError):
        return "none"
    if not isinstance(ctx, dict) or not ctx.get("issueNumber"):
        return "none"
    branch = (_git(cwd, "rev-parse", "--abbrev-ref", "HEAD") or "").strip()
    return "match" if branch and ctx.get("branch") == branch else "stale"


def repo_of(cwd):
    top = _git(cwd, "rev-parse", "--show-toplevel") if cwd else None
    return os.path.basename(top.strip()) if top else None


def record(payload):
    command = (payload.get("tool_input") or {}).get("command")
    if not isinstance(command, str):
        return
    route = route_of(command)
    if route is None:
        return
    cwd, how = effective_cwd(command, payload.get("cwd"))
    row = {
        "at": datetime.now(timezone.utc).isoformat(timespec="seconds"),
        "session": str(payload.get("session_id") or "")[:12],
        "route": route,
        "kind": kind_of(command, cwd)
        if cwd
        else ("amend" if is_amend(command) else None),
        "ctx": context_of(cwd, str(payload.get("session_id") or "")) if cwd else None,
        "signoff": signoff_of(cwd) if cwd else None,
        "repo": repo_of(cwd),
        "cwd": how,
    }
    directory = log_dir()
    os.makedirs(directory, exist_ok=True)
    with open(os.path.join(directory, "log.jsonl"), "a", encoding="utf-8") as fh:
        fh.write(json.dumps(row, ensure_ascii=False) + "\n")


def report():
    path = os.path.join(log_dir(), "log.jsonl")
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
    print(
        f"  by repo: {count(rows, 'repo')}   cwd: {count(rows, 'cwd')}   (unknown = a `cd` that could not be resolved, so no claim)"
    )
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
