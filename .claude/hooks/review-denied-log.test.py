#!/usr/bin/env python3
# SPDX-License-Identifier: Apache-2.0
"""Tests for review-denied-log.py (flowos-ops#3151) and for what pending_reviews.prompt_output does with its rows. The hook is driven as a subprocess, so the
fail-open guard in __main__ is reached; the payload has the fields code.claude.com/docs/en/hooks.md names for PermissionDenied."""

import json
import os
import subprocess
import sys
import tempfile
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
HOOK = HERE / "review-denied-log.py"
sys.path.insert(0, str(HERE))
import pending_reviews as pr  # noqa: E402

failures = []


def check(name, ok):
    print(("  ✓ " if ok else "  ✗ ") + name)
    if not ok:
        failures.append(name)


SESSION = "abcdef0123456789"
ITEMS = [
    {
        "repo": "DMykhalchenko/FlowOS",
        "pr": 11414,
        "author": "Brushka",
        "age_seconds": 7200,
    },
    {
        "repo": "DMykhalchenko/FlowOS",
        "pr": 11421,
        "author": "Brushka",
        "age_seconds": 3600,
    },
]

with tempfile.TemporaryDirectory() as tmp:
    env = {**os.environ, "TMPDIR": tmp}
    log = Path(tmp, "flowos-reviews", "denied.jsonl")

    def denied(command, tool="Bash", session=SESSION, **extra):
        payload = {
            "hook_event_name": "PermissionDenied",
            "tool_name": tool,
            "tool_input": {"command": command},
            "session_id": session,
            "cwd": tmp,
            "reason": "[Destructive or Unwanted Actions] approving a peer's PR",
            **extra,
        }
        return subprocess.run(
            [sys.executable, str(HOOK)],
            input=json.dumps(payload),
            capture_output=True,
            text=True,
            env=env,
        )

    def rows():
        return (
            [json.loads(line) for line in log.read_text().splitlines()]
            if log.exists()
            else []
        )

    r = denied(
        "flowos pr review 11414 --repo DMykhalchenko/FlowOS --approve --file /tmp/b.md"
    )
    check(
        "a denied `flowos pr review` writes one row and prints nothing",
        r.returncode == 0 and r.stdout == "" and len(rows()) == 1,
    )
    row = rows()[0]
    check(
        "the row carries repo, number, reason and 8 characters of the session",
        (row["repo"], row["pr"], row["session"])
        == ("DMykhalchenko/FlowOS", 11414, SESSION[:8])
        and "Destructive" in row["reason"],
    )
    denied("gh pr review 11421 --comment -b x")
    check(
        "a denied `gh pr review` is a row too",
        len(rows()) == 2 and rows()[1]["pr"] == 11421,
    )
    before = len(rows())
    denied("flowos pr merge 11414")
    denied("rm -rf /tmp/x")
    denied("flowos pr review 11414", tool="Read")
    check("a denied call that is not a PR review writes nothing", len(rows()) == before)
    for raw in ("not json", "[1]", "{}"):
        r = subprocess.run(
            [sys.executable, str(HOOK)],
            input=raw,
            capture_output=True,
            text=True,
            env=env,
        )
        check(f"{raw!r} fails open", r.returncode == 0 and len(rows()) == before)

    # ---- what the prompt does with the rows ---------------------------------------------------------------------------------
    os.environ["TMPDIR"] = tmp
    now = time.time()
    first = pr.prompt_output(ITEMS, SESSION, now)
    check(
        "the first prompt says the refusal once, with the reason and who can unblock it, for each refused PR",
        len(first) == 2
        and all(
            "refused by the permission classifier" in line and "owner" in line
            for line in first
        )
        and "Destructive" in first[0],
    )
    check(
        "…and does not say «review it this turn» for them",
        not any("review it this turn" in line for line in first),
    )
    second = pr.prompt_output(ITEMS, SESSION, now + 60)
    check("the next prompt is silent about them", second == [])
    other = pr.prompt_output(ITEMS, "99999999zzzz", now)
    check(
        "a session that was not refused still gets the ordinary line for both",
        len(other) == 2 and all("review it this turn" in line for line in other),
    )
    mixed = pr.prompt_output(
        ITEMS
        + [
            {
                "repo": "DMykhalchenko/FlowOS",
                "pr": 11500,
                "author": "Brushka",
                "age_seconds": 60,
            }
        ],
        SESSION,
        now + 120,
    )
    check(
        "a PR that was not refused is still said on every prompt",
        len(mixed) == 1 and "11500" in mixed[0] and "review it this turn" in mixed[0],
    )
    stale = pr.prompt_output(ITEMS, SESSION, now + pr.DENIED_TTL_SECONDS + 10)
    check(
        "a refusal older than twelve hours no longer quiets the line",
        len(stale) == 2 and all("review it this turn" in line for line in stale),
    )
    check("no session id means no quieting", len(pr.prompt_output(ITEMS, "", now)) == 2)

print("\nALL PASSED" if not failures else f"\n{len(failures)} FAILED")
sys.exit(1 if failures else 0)
