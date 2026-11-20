#!/usr/bin/env python3
"""Tests for handoff.py — driven as a subprocess, one case per branch (#2545)."""

import json
import os
import re
import subprocess
import sys
import tempfile
from pathlib import Path

HOOK = Path(__file__).with_name("handoff.py")


def run():
    failures = []

    def check(name, cond):
        print(f"  {'✓' if cond else '✗'} {name}")
        if not cond:
            failures.append(name)

    with tempfile.TemporaryDirectory() as tmp:
        project = os.path.join(tmp, "proj")
        os.makedirs(project)
        mem = os.path.join(tmp, "mem")
        os.makedirs(mem)
        subprocess.run(["git", "init", "-q", project], check=True)

        def call(args, payload=None, **env_extra):
            env = {
                **os.environ,
                "TMPDIR": tmp,
                "CLAUDE_PROJECT_DIR": project,
                "FLOWOS_MEMORY_DIR": mem,
                **env_extra,
            }
            return subprocess.run(
                [sys.executable, str(HOOK), *args],
                input=json.dumps(payload) if payload is not None else "",
                capture_output=True,
                text=True,
                env=env,
                cwd=project,
            )

        def inject(source="clear", **env):
            return call(["--inject"], {"session_id": "s", "source": source}, **env)

        def context(r):
            return (
                json.loads(r.stdout)["hookSpecificOutput"]["additionalContext"]
                if r.stdout
                else ""
            )

        # --- nothing stored → only the bootstrap (a separate handler), nothing from here
        check("no hand-off → nothing injected", inject().stdout == "")

        # --- write
        r = call(["write"])
        check("write without --next is refused", r.returncode == 2)
        r = call(["write", "--next", "open the PR for #2873", "--note", "CI pending"])
        check(
            "write stores the hand-off",
            r.returncode == 0 and "hand-off written" in r.stdout,
        )
        check(
            "write prints the memory revision procedure before the clear",
            "Memory revision" in r.stdout and "learned-patterns.md" in r.stdout,
        )

        # --- inject
        check(
            "a startup is not a clear: nothing injected", inject("startup").stdout == ""
        )
        text = context(inject())
        check(
            "a clear injects the hand-off",
            "open the PR for #2873" in text and "CI pending" in text,
        )
        check("no pair prompt when pair mode was off", "Pair mode was on" not in text)
        check("consumed once: the next clear replays nothing", inject().stdout == "")

        # --- pair mode
        call(["write", "--next", "carry on", "--pair", "Tesseract"])
        text = context(inject("compact"))
        check(
            "pair mode on → the pair prompt comes with the hand-off",
            "Pair mode was on" in text and "Tesseract" in text and "carry on" in text,
        )

        # --- stale
        call(["write", "--next", "old work"])
        path = next(Path(tmp, "flowos-handoff").glob("*.md"))
        path.write_text(
            re.sub(
                r"written_at: \d+",
                "written_at: 1",
                path.read_text(encoding="utf-8"),
                count=1,
            ),
            encoding="utf-8",
        )
        check("a hand-off older than a day injects nothing", inject().stdout == "")

        # --- the context nudge
        os.makedirs(Path(tmp, "flowos-context"), exist_ok=True)
        Path(tmp, "flowos-context", "n1.json").write_text(
            json.dumps({"pct": 72}), encoding="utf-8"
        )
        r = call(["--nudge"], {"session_id": "n1"})
        check(
            "context at 72% → one nudge naming the hand-off and /clear",
            "72%" in context(r)
            and "handoff.py write" in context(r)
            and "/clear" in context(r),
        )
        check("…once per session", call(["--nudge"], {"session_id": "n1"}).stdout == "")
        Path(tmp, "flowos-context", "n2.json").write_text(
            json.dumps({"pct": 40}), encoding="utf-8"
        )
        check(
            "context at 40% → silent",
            call(["--nudge"], {"session_id": "n2"}).stdout == "",
        )
        check(
            "no reading for the session → silent, not a guess",
            call(["--nudge"], {"session_id": "n3"}).stdout == "",
        )

        # --- the 150-line memory rule
        Path(mem, "MEMORY.md").write_text(
            "\n".join(f"- line {i}" for i in range(149)), encoding="utf-8"
        )
        check(
            "149 lines → no memory nudge",
            call(["--nudge"], {"session_id": "m1"}).stdout == "",
        )
        Path(mem, "MEMORY.md").write_text(
            "\n".join(f"- line {i}" for i in range(150)), encoding="utf-8"
        )
        text = context(call(["--nudge"], {"session_id": "m2"}))
        check(
            "150 lines → the revision, once", "150 lines" in text and "80–100" in text
        )
        check("…once per session", call(["--nudge"], {"session_id": "m2"}).stdout == "")
        check(
            "the threshold is configurable",
            "(the rule is 10)"
            in context(
                call(["--nudge"], {"session_id": "m3"}, FLOWOS_MEMORY_LINES="10")
            ),
        )

        # --- report
        rep = call(["--report"]).stdout
        check(
            "report counts written, carried and stale",
            "hand-offs written: 3" in rep
            and "carried a continuation: 2" in rep
            and "ignored as stale: 1" in rep,
        )
        check("report says what it cannot measure", "not measurable" in rep)

        # --- fail-open
        check(
            "unparseable payload → fail-open", call(["--inject"], None).returncode == 0
        )
        check(
            "unknown mode → fail-open",
            call(["--nope"], {"session_id": "x"}).returncode == 0,
        )

    print(f"{'FAILED' if failures else 'OK'}: {len(failures)} failure(s)")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
