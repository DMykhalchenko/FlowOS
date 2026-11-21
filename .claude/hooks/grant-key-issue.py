#!/usr/bin/env python3
"""grant-key-issue — a strict session asks for its own key at its start (flowos-ops#2993/#2916, layer 9).

`SessionStart`. Strict mode (flowos-ops layer 8) honours a session's grants only together with a key the
daemon issued to THAT session, once, before the session held any grant. This hook is the moment that key is
asked for: when the session was started with `FLOWOS_GRANT_STRICT=1` in its environment (a subagent launch, a
launcher that wants the proof), it runs `flowos grant key issue --session <payload session_id>`. The CLI makes
the mode-600 file on tmpfs first, asks the daemon, fills the file, and prints a path and an expiry — never the
key — so nothing here ever sees it.

Why the start of the session and nowhere else: the key is issued only to a session that has never held a grant,
and the first caller wins. The session id is not a secret; at SessionStart nobody else has seen it yet.

What it decides, each a test:

* **Not strict → silent, and no process is started.** Only `FLOWOS_GRANT_STRICT` set to `1` / `true` / `yes`.
* **A `resume` or `compact` start asks for nothing**: the session keeps the key it was given (the file is on
  tmpfs and the daemon never issues a second one), or never had one.
* **No session id in the payload → nothing is asked**, and the agent is told.
* **It says what happened, in one line and never with a key**: `strict: key issued …`, or `NOT strict:` with
  the reason (no `flowos`, a CLI without `grant`, a daemon that refused or did not answer within
  `FLOWOS_GRANT_KEY_TIMEOUT`). A strict session that could not get its key is simply not strict, and the line
  says so, so the launcher is not left believing otherwise.
* **Fail-open.** It never blocks the start of a session.

Limits: it can only ask. The daemon refuses a key to a session that has held a grant, so a session that
already redeemed a phrase before this hook ran stays as it is. The key proves «this call came from a process
that was given the key», not a sandbox: a process of the same unix user can read the file.

Settings wiring is protected core and the owner's; this file does nothing until `settings.json` calls it.
"""

import json
import os
import re
import shutil
import subprocess
import sys
import time

TIMEOUT = float(os.environ.get("FLOWOS_GRANT_KEY_TIMEOUT", "15"))
MAX_OUTPUT = 300
SKIP_SOURCES = {"resume", "compact"}
TRUE_VALUES = {"1", "true", "yes"}


def state_dir():
    base = os.environ.get("TMPDIR") or "/tmp"
    return os.path.join(base, "flowos-grant-key-issue")


def log(outcome, session):
    """One row per attempt: when, which session (first 8 characters), what came of it. Never a key."""
    try:
        os.makedirs(state_dir(), exist_ok=True)
        with open(os.path.join(state_dir(), "log.jsonl"), "a", encoding="utf-8") as fh:
            row = {"at": time.time(), "session": session[:8], "outcome": outcome}
            fh.write(json.dumps(row) + "\n")
    except OSError:
        pass


def strict_requested():
    return (os.environ.get("FLOWOS_GRANT_STRICT") or "").strip().lower() in TRUE_VALUES


def issue(session):
    """Runs `flowos grant key issue`. Returns (ok, text) — text is the CLI's own one line, cut short."""
    exe = shutil.which("flowos")
    if exe is None:
        return False, "the flowos CLI is not on PATH"
    try:
        done = subprocess.run(
            [exe, "grant", "key", "issue", "--session", session],
            capture_output=True,
            text=True,
            timeout=TIMEOUT,
            env={**os.environ, "NO_COLOR": "1"},
        )
    except subprocess.TimeoutExpired:
        return False, f"flowos did not answer within {TIMEOUT:g}s"
    except OSError as err:
        return False, f"flowos could not run ({err.__class__.__name__})"
    text = " ".join(((done.stdout or "") + " " + (done.stderr or "")).split())[
        :MAX_OUTPUT
    ]
    return done.returncode == 0, text or f"flowos exited {done.returncode}"


def expiry(text):
    """«until 2026-11-22 10:00Z» out of the CLI's line — and nothing else of it, so the context never carries the path of the key file."""
    found = re.search(r"until (\d{4}-\d{2}-\d{2} \d{2}:\d{2}Z)", text)
    return f"key issued until {found.group(1)}" if found else "key issued"


def explain(text):
    """What a failure means for the session, from the CLI's own words. A key that is already there is not a failure: the session was strict before this ran."""
    if "KeyAlreadyIssued" in text or "key file may already exist" in text:
        return True, "this session already has a key — nothing changed"
    if "KeyAfterGrant" in text:
        return (
            False,
            "no key was issued (this session had already held a grant, and a key comes before any grant)",
        )
    return False, f"no key was issued ({text})"


def say(text):
    print(
        json.dumps(
            {
                "hookSpecificOutput": {
                    "hookEventName": "SessionStart",
                    "additionalContext": "grant-key-issue (the hook, not the owner's words): "
                    + text,
                }
            }
        )
    )


def main():
    try:
        payload = json.load(sys.stdin)
    except Exception:
        return 0
    if not isinstance(payload, dict) or not strict_requested():
        return 0
    if str(payload.get("source") or "").strip().lower() in SKIP_SOURCES:
        return 0

    session = str(payload.get("session_id") or "").strip()
    if not session:
        say(
            "NOT strict: the start of this session carried no session id, so no key was asked for."
        )
        return 0

    mine = (os.environ.get("CLAUDE_CODE_SESSION_ID") or "").strip().lower()
    if mine and mine != session.lower():
        # The CLI looks the key up by CLAUDE_CODE_SESSION_ID; a key stored under another id would be a session that is strict and cannot prove it.
        log("id-mismatch", session)
        say(
            "NOT strict: the session id of this start differs from CLAUDE_CODE_SESSION_ID, so no key was asked for (a key under one id would never be found under the other)."
        )
        return 0

    ok, text = issue(session)
    if ok:
        log("issued", session)
        say(f"strict: {expiry(text)}. Its grants now count only with it.")
        return 0

    already, why = explain(text)
    log("already" if already else "failed", session)
    if already:
        say(f"strict: {why}.")
    else:
        say(f"NOT strict: {why}. This session's grants count without one.")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except SystemExit:
        raise
    except BaseException:
        sys.exit(0)
