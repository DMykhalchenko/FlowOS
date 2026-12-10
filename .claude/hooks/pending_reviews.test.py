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


def _env_seen_by_flowos(call):
    """Run `call` with FLOWOS_OUTPUT=plain in the environment and subprocess.run stubbed; return the env the hook handed to flowos (None when it passed none)."""
    seen = {}

    def fake(*args, **kwargs):
        seen["env"] = kwargs.get("env")
        return subprocess.CompletedProcess(args, 0, stdout="", stderr="")

    real_run, real_env = subprocess.run, os.environ.get("FLOWOS_OUTPUT")
    subprocess.run, os.environ["FLOWOS_OUTPUT"] = fake, "plain"
    try:
        call()
    finally:
        subprocess.run = real_run
        if real_env is None:
            del os.environ["FLOWOS_OUTPUT"]
        else:
            os.environ["FLOWOS_OUTPUT"] = real_env
    return seen.get("env")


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
    # flowos-ops#3349: a CLOSED PR whose review request still stands in `flowos review list` is left out of the prompt line,
    # and the same PR reopened is back (the positive half, so the filter is shown to answer both ways).
    check(
        "a closed PR with its review request standing is not awaiting; reopened, it is",
        pr.pending(TABLE, fetch=lambda repo, n: info([], state="CLOSED")) == []
        and len(pr.pending(TABLE, fetch=lambda repo, n: info([], state="OPEN"))) == 1,
    )

    # flowos-ops#2942: a PR whose own title says nobody is to review or merge it is not waiting on anyone.
    def titled(title, **extra):
        return {**info([]), "title": title, **extra}

    for title in (
        "chore: scratch repro A (not for merge)",
        "chore: scratch live check of flowos-ops#2957 (NOT FOR MERGE)",
        "scratch: closing-reference repro for #2950 (delete me)",
    ):
        check(
            f"a scratch PR is not awaiting: {title[:40]}",
            not pr.is_unreviewed(titled(title)),
        )
    check(
        "a draft is not awaiting",
        not pr.is_unreviewed(titled("feat: a thing", isDraft=True)),
    )
    check(
        "an ordinary title that merely contains the letters is still awaiting",
        pr.is_unreviewed(
            titled("fix(cli): scratchpad paths are resolved from the session")
        ),
    )
    check("a PR with no title field is still awaiting", pr.is_unreviewed(info([])))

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

    with tempfile.TemporaryDirectory() as tmp:
        real_tmp = os.environ.get("TMPDIR")
        os.environ["TMPDIR"] = tmp
        try:
            seen = _env_seen_by_flowos(pr.load_pending)
        finally:
            if real_tmp is None:
                del os.environ["TMPDIR"]
            else:
                os.environ["TMPDIR"] = real_tmp
    check(
        "flowos is run with FLOWOS_OUTPUT=decorated even when the session says plain (the hook reads boxed output, flowos-ops#2928)",
        seen is not None
        and seen.get("FLOWOS_OUTPUT") == "decorated"
        and "PATH" in seen,
    )

    print(f"\n{'FAILED: ' + str(len(failures)) if failures else 'all passed'}")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
