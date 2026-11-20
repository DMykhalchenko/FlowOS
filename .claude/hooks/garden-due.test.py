#!/usr/bin/env python3
"""Tests for garden-due.py — subprocesses, a fake `gh` that counts its calls (#2545)."""

import json
import os
import stat
import subprocess
import sys
import tempfile
from pathlib import Path

HOOK = Path(__file__).with_name("garden-due.py")


def run():
    failures = []

    def check(name, cond):
        print(f"  {'✓' if cond else '✗'} {name}")
        if not cond:
            failures.append(name)

    with tempfile.TemporaryDirectory() as tmp:
        proj = Path(tmp, "proj")
        (proj / ".claude" / "rules").mkdir(parents=True)
        mem = Path(tmp, "mem")
        mem.mkdir()
        calls = Path(tmp, "gh-calls")
        gh = Path(tmp, "fake-gh")
        gh.write_text(
            "#!/usr/bin/env python3\n"
            "import os,sys\n"
            f"open({str(calls)!r},'a').write('x')\n"
            "if os.environ.get('FAKE_GH_FAIL'): sys.exit(1)\n"
            "print(os.environ.get('FAKE_GH_JSON','[]'))\n",
            encoding="utf-8",
        )
        gh.chmod(gh.stat().st_mode | stat.S_IEXEC)
        n = {"i": 0}

        def issues(**per_category):
            return json.dumps(
                [
                    {"labels": [{"name": "self-improve"}, {"name": c}]}
                    for c, k in per_category.items()
                    for _ in range(k)
                ]
            )

        def call(fresh=True, **env_extra):
            if fresh:
                n["i"] += 1
            env = {
                **os.environ,
                "TMPDIR": str(Path(tmp, f"t{n['i']}")),
                "CLAUDE_PROJECT_DIR": str(proj),
                "FLOWOS_MEMORY_DIR": str(mem),
                "FLOWOS_GH_BIN": str(gh),
                **env_extra,
            }
            Path(env["TMPDIR"]).mkdir(exist_ok=True)
            r = subprocess.run(
                [sys.executable, str(HOOK)],
                input="{}",
                capture_output=True,
                text=True,
                env=env,
            )
            return (
                json.loads(r.stdout)["hookSpecificOutput"]["additionalContext"]
                if r.stdout
                else ""
            )

        # --- below every limit
        mem.joinpath("MEMORY.md").write_text("- a\n" * 10, encoding="utf-8")
        check(
            "below every limit → silent",
            call(FAKE_GH_JSON=issues(**{"tool-bug": 2})) == "",
        )

        # --- the backlog trigger
        text = call(FAKE_GH_JSON=issues(**{"tool-bug": 5, "cli-gap": 1}))
        check(
            "5 open self-improve issues of one kind → due, naming the kind",
            "/garden" in text and "tool-bug" in text and "cli-gap" not in text,
        )
        check("…4 is not enough", call(FAKE_GH_JSON=issues(**{"tool-bug": 4})) == "")
        check(
            "the limit is configurable",
            "instruction-gap"
            in call(
                FAKE_GH_JSON=issues(**{"instruction-gap": 2}),
                FLOWOS_GARDEN_CATEGORY_LIMIT="2",
            ),
        )

        # --- the size trigger
        proj.joinpath(".claude", "rules", "learned-gotchas.md").write_text(
            "x\n" * 200, encoding="utf-8"
        )
        text = call(FAKE_GH_JSON="[]")
        check(
            "a living rules file over its limit → due, naming the file",
            "learned-gotchas.md" in text and "budget" in text,
        )
        proj.joinpath(".claude", "rules", "learned-gotchas.md").write_text(
            "x\n", encoding="utf-8"
        )
        mem.joinpath("MEMORY.md").write_text("- a\n" * 125, encoding="utf-8")
        check(
            "MEMORY.md past the warning line → due",
            "MEMORY.md" in call(FAKE_GH_JSON="[]"),
        )
        mem.joinpath("MEMORY.md").write_text("- a\n" * 10, encoding="utf-8")

        # --- once a day
        tmp_dir = str(Path(tmp, "t-shared"))
        Path(tmp_dir).mkdir()
        first = call(
            fresh=False, TMPDIR=tmp_dir, FAKE_GH_JSON=issues(**{"tool-bug": 5})
        )
        second = call(
            fresh=False, TMPDIR=tmp_dir, FAKE_GH_JSON=issues(**{"tool-bug": 5})
        )
        third = call(
            fresh=False,
            TMPDIR=tmp_dir,
            FAKE_GH_JSON=issues(**{"tool-bug": 5}),
            FLOWOS_GARDEN_CACHE_HOURS="0",
            FAKE_GH_FAIL="",
        )
        check(
            "said once, then silent for the same reason within a day",
            first != "" and second == "" and third == "",
        )
        proj.joinpath(".claude", "rules", "learned-gotchas.md").write_text(
            "x\n" * 200, encoding="utf-8"
        )
        check(
            "a NEW reason speaks again",
            "learned-gotchas.md"
            in call(
                fresh=False, TMPDIR=tmp_dir, FAKE_GH_JSON=issues(**{"tool-bug": 5})
            ),
        )
        proj.joinpath(".claude", "rules", "learned-gotchas.md").write_text(
            "x\n", encoding="utf-8"
        )

        # --- the cache
        calls.write_text("", encoding="utf-8")
        shared = str(Path(tmp, "t-cache"))
        Path(shared).mkdir()
        call(fresh=False, TMPDIR=shared, FAKE_GH_JSON=issues(**{"tool-bug": 1}))
        call(fresh=False, TMPDIR=shared, FAKE_GH_JSON=issues(**{"tool-bug": 1}))
        check(
            "the backlog is read once within the cache window",
            calls.read_text(encoding="utf-8") == "x",
        )
        call(
            fresh=False,
            TMPDIR=shared,
            FAKE_GH_JSON=issues(**{"tool-bug": 1}),
            FLOWOS_GARDEN_CACHE_HOURS="0",
        )
        check(
            "and again when the cache is turned off",
            calls.read_text(encoding="utf-8") == "xx",
        )

        # --- unknown is silent
        check("gh failing → silent", call(FAKE_GH_FAIL="1") == "")
        check("gh missing → silent", call(FLOWOS_GH_BIN=str(Path(tmp, "nope"))) == "")
        proj.joinpath(".claude", "rules", "learned-gotchas.md").write_text(
            "x\n" * 200, encoding="utf-8"
        )
        check(
            "…but the size trigger still stands without gh",
            "learned-gotchas.md" in call(FAKE_GH_FAIL="1"),
        )

        # --- fail-open
        r = subprocess.run(
            [sys.executable, str(HOOK)],
            input="not json",
            capture_output=True,
            text=True,
            env={
                **os.environ,
                "TMPDIR": tmp,
                "CLAUDE_PROJECT_DIR": str(proj),
                "FLOWOS_MEMORY_DIR": str(mem),
                "FLOWOS_GH_BIN": str(Path(tmp, "nope")),
            },
        )
        check("garbage on stdin → fail-open", r.returncode == 0)

    print(f"{'FAILED' if failures else 'OK'}: {len(failures)} failure(s)")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
