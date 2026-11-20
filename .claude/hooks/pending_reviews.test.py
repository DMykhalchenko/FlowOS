#!/usr/bin/env python3
# SPDX-License-Identifier: Apache-2.0
"""Tests for pending_reviews.py and its two callers (flowos-ops#2904): the table reader, the filter, the
silent case, and the real `handoff.py --prompt` against a fake `flowos` and `gh`."""

import json
import os
import stat
import subprocess
import sys
import tempfile
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import pending_reviews as pr  # noqa: E402

TABLE = """\
┌──────────────┬───┬──────────────┬──────────────┬──────────────┬──────────────┐
│ Repo         │ # │           PR │ Status       │ Reviewer     │ GitHub       │
│              │   │              │              │              │ review       │
├──────────────┼───┼──────────────┼──────────────┼──────────────┼──────────────┤
│ DMykhalchenk │ — │       11077  │ github       │ to review ·  │ DMykhalchenk │
│ o/FlowOS     │   │      784a046 │ requested    │ opened by    │ o,           │
│              │   │              │              │ Brushka      │ flowos-qual  │
├──────────────┼───┼──────────────┼──────────────┼──────────────┼──────────────┤
│ DMykhalchenk │ — │       11076  │ github       │ unassigned · │ DMykhalchenk │
│ o/FlowOS     │   │      4f9773a │ requested    │ your PR      │ o            │
└──────────────┴───┴──────────────┴──────────────┴──────────────┴──────────────┘
"""
NOW = time.time()


def iso(ago):
    return time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime(NOW - ago))


def run():
    failures = []

    def check(name, cond):
        print(f"  {'✓' if cond else '✗'} {name}")
        if not cond:
            failures.append(name)

    rows = pr.awaiting_rows(TABLE)
    check(
        "a wrapped row is rebuilt: repo joined mid-word, author read from «opened by»",
        rows == [{"repo": "DMykhalchenko/FlowOS", "pr": 11077, "author": "Brushka"}],
    )
    check(
        "my own PR («your PR») is never awaiting", all(r["pr"] != 11076 for r in rows)
    )
    # flowos-ops#2904 follow-up: an author the daemon cannot name is not a partner (Brushka's own ops#2931 read «opened by unknown»).
    unknown_table = TABLE.replace("Brushka", "unknown")
    check(
        "a row whose author reads «unknown» is not awaiting (the named author above is: the positive half)",
        pr.awaiting_rows(unknown_table) == [] and len(rows) == 1,
    )
    check(
        "an empty or unreadable table gives no rows",
        pr.awaiting_rows("") == [] and pr.awaiting_rows("nonsense") == [],
    )

    def info(reviews, state="OPEN", author="flowos-daemon"):
        return {
            "createdAt": iso(7200),
            "state": state,
            "author": {"login": author},
            "reviews": [{"author": {"login": a}} for a in reviews],
        }

    check("no review yet → unreviewed", pr.is_unreviewed(info([])))
    check(
        "only the owner's review → still awaiting me",
        pr.is_unreviewed(info(["DMykhalchenko"])),
    )
    check(
        "a review by the PR's own author does not count",
        pr.is_unreviewed(info(["flowos-daemon"])),
    )
    check(
        "a partner's review → not awaiting",
        not pr.is_unreviewed(info(["flowos-qualityassurance"])),
    )
    check("a merged PR is not awaiting", not pr.is_unreviewed(info([], state="MERGED")))

    got = pr.pending(TABLE, NOW, fetch=lambda repo, n: info([]))
    check(
        "pending carries the age",
        len(got) == 1 and got[0]["age_seconds"] in range(7199, 7203),
    )
    lines = pr.prompt_lines(got)
    check(
        "the prompt line names PR, author and age",
        len(lines) == 1
        and "#11077" in lines[0]
        and "Brushka" in lines[0]
        and "2 h" in lines[0],
    )
    check(
        "none pending → no prompt line and no banner (negative control)",
        pr.prompt_lines([]) == [] and pr.banner([]) == "",
    )
    check(
        "a reviewed PR is dropped",
        pr.pending(TABLE, NOW, fetch=lambda r, n: info(["flowos-qualityassurance"]))
        == [],
    )
    check(
        "an unreadable gh drops the row, never invents one",
        pr.pending(TABLE, NOW, fetch=lambda r, n: None) == [],
    )
    check(
        "the banner gives the count and the OLDEST age",
        "1 partner PR" in pr.banner(got) and "2 h" in pr.banner(got),
    )
    check(
        "age formats",
        pr.fmt_age(90) == "1 min"
        and pr.fmt_age(7300) == "2 h"
        and pr.fmt_age(200000) == "2 d"
        and pr.fmt_age(None) == "?",
    )

    with tempfile.TemporaryDirectory() as tmp:
        bindir = os.path.join(tmp, "bin")
        os.makedirs(bindir)
        project = os.path.join(tmp, "proj")
        os.makedirs(project)
        subprocess.run(["git", "init", "-q", project], check=True)

        def fake(name, body):
            path = os.path.join(bindir, name)
            Path(path).write_text("#!/bin/sh\n" + body)
            os.chmod(path, os.stat(path).st_mode | stat.S_IEXEC)

        table_file = os.path.join(tmp, "table.txt")
        Path(table_file).write_text(TABLE)
        fake("flowos", f"cat {table_file}\n")
        reviews = os.path.join(tmp, "reviews.json")
        Path(reviews).write_text(json.dumps(info([])))
        fake("gh", f"cat {reviews}\n")

        def prompt(text, **env):
            e = {
                **os.environ,
                "PATH": bindir + os.pathsep + os.environ["PATH"],
                "TMPDIR": tmp,
                "CLAUDE_PROJECT_DIR": project,
                "FLOWOS_SESSION_NAME": "t-session",
                **env,
            }
            return subprocess.run(
                [sys.executable, str(HERE / "handoff.py"), "--prompt"],
                input=json.dumps({"session_id": "s", "prompt": text}),
                capture_output=True,
                text=True,
                env=e,
                cwd=project,
            )

        check(
            "pair mode off → silent even with a PR waiting",
            prompt("hello").stdout == "",
        )
        prompt("/pair-work partner=Brushka")
        r = prompt("next thing")
        check(
            "pair mode on, a PR waiting → one line naming it",
            "#11077" in r.stdout and "Brushka" in r.stdout,
        )
        r = prompt(
            "<task-notification>\n<event>review requested</event>\n</task-notification>"
        )
        check(
            "a Monitor event turn gets the line too (that is when to look)",
            "#11077" in r.stdout,
        )
        Path(reviews).write_text(json.dumps(info(["flowos-qualityassurance"])))
        for f in Path(tmp).glob("flowos-reviews/*.json"):
            f.unlink()
        r = prompt("and now")
        check("once reviewed → silent (negative control)", r.stdout == "")
        fake("flowos", "exit 1\n")
        for f in Path(tmp).glob("flowos-reviews/*.json"):
            f.unlink()
        r = prompt("daemon down")
        check(
            "the daemon unreachable → silent and exit 0",
            r.stdout == "" and r.returncode == 0,
        )

    print(f"\n{'FAILED: ' + str(len(failures)) if failures else 'all passed'}")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
