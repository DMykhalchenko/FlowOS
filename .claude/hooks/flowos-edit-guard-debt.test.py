#!/usr/bin/env python3
"""Tests for the untracked-debt rule of flowos-edit-guard.py (flowos-ops#2887) — driven as subprocesses (#2545)."""

import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path

GUARD = Path(__file__).with_name("flowos-edit-guard.py")


def run():
    failures = []

    def check(name, cond):
        print(f"  {'✓' if cond else '✗'} {name}")
        if not cond:
            failures.append(name)

    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        (root / "src").mkdir()
        (root / "docs").mkdir()
        existing = root / "src" / "Old.cs"
        existing.write_text(
            "// TODO: an old marker nobody touched\nvar a = 1;\n", encoding="utf-8"
        )

        def call(tool_input, **env):
            e = {**os.environ, "CLAUDE_PROJECT_DIR": str(root), **env}
            return subprocess.run(
                [sys.executable, str(GUARD)],
                input=json.dumps({"tool_input": tool_input}),
                capture_output=True,
                text=True,
                env=e,
            )

        def edit(rel, old, new):
            return call(
                {"file_path": str(root / rel), "old_string": old, "new_string": new}
            )

        def write(rel, content):
            return call({"file_path": str(root / rel), "content": content})

        r = edit("src/Old.cs", "var a = 1;", "var a = 1; // TODO: handle the null case")
        check(
            "an added TODO without an issue reference is refused (exit 2)",
            r.returncode == 2,
        )
        check(
            "the refusal names the way out: do it here, or file it and put #N on the line",
            "THIS task" in r.stderr
            and "issue create" in r.stderr
            and "#N" in r.stderr
            and "Found along the way" in r.stderr,
        )
        check(
            "FIXME and HACK count",
            edit("src/Old.cs", "var a = 1;", "// FIXME later").returncode == 2
            and edit("src/Old.cs", "var a = 1;", "// HACK around it").returncode == 2,
        )
        check(
            "a Workaround: comment without a link is refused",
            edit(
                "src/Old.cs",
                "var a = 1;",
                "// Workaround: the upstream bug — remove when it is fixed",
            ).returncode
            == 2,
        )
        check(
            "…with the issue link on the line it passes",
            edit(
                "src/Old.cs",
                "var a = 1;",
                "// Workaround: the upstream bug — remove when fixed (#4521)",
            ).returncode
            == 0,
        )
        check(
            "TODO with #N passes",
            edit(
                "src/Old.cs", "var a = 1;", "// TODO(#123): handle the null case"
            ).returncode
            == 0,
        )
        check(
            "TODO with owner/repo#N passes",
            edit(
                "src/Old.cs",
                "var a = 1;",
                "// FIXME DMykhalchenko/flowos-ops#2887 is the real fix",
            ).returncode
            == 0,
        )
        check(
            "a marker on a line the edit leaves alone is not this edit's debt",
            edit(
                "src/Old.cs",
                "// TODO: an old marker nobody touched\nvar a = 1;",
                "// TODO: an old marker nobody touched\nvar a = 2;",
            ).returncode
            == 0,
        )
        check(
            "whole words only: HACKATHON, todo and Todos pass",
            edit(
                "src/Old.cs", "var a = 1;", "// the HACKATHON todo list and Todos"
            ).returncode
            == 0,
        )
        check(
            "a new file with a bare TODO is refused",
            write("src/New.cs", "// TODO: later\n").returncode == 2,
        )
        check(
            "a Write that keeps an existing marker line passes",
            write(
                "src/Old.cs", "// TODO: an old marker nobody touched\nvar a = 3;\n"
            ).returncode
            == 0,
        )
        check(
            "docs and unknown extensions are silent",
            write("docs/x.md", "TODO: write this").returncode == 0
            and write("src/data.json", "TODO").returncode == 0,
        )
        check(
            "the guard's own files (they name the markers) are exempt",
            write(
                ".claude/hooks/flowos-edit-guard-debt.test.py", "# TODO fixture\n"
            ).returncode
            == 0,
        )
        check(
            "a python and a shell file are covered",
            write("src/x.py", "# TODO: later\n").returncode == 2
            and write("src/x.sh", "# FIXME later\n").returncode == 2,
        )
        check(
            "the flowos-guard:allow marker passes it",
            edit(
                "src/Old.cs",
                "var a = 1;",
                "// TODO: not debt, a literal in a fixture flowos-guard:allow",
            ).returncode
            == 0,
        )
        check(
            "FLOWOS_GUARD_OFF=1 passes it",
            call(
                {
                    "file_path": str(root / "src/Old.cs"),
                    "old_string": "var a = 1;",
                    "new_string": "// TODO later",
                },
                FLOWOS_GUARD_OFF="1",
            ).returncode
            == 0,
        )
        check(
            "an unreadable payload fails open",
            subprocess.run(
                [sys.executable, str(GUARD)],
                input="nope",
                capture_output=True,
                text=True,
            ).returncode
            == 0,
        )

        check(
            "re-indenting a line that already has a TODO is not new debt (review of #11034)",
            edit(
                "src/Old.cs",
                "    x(); // TODO: later",
                "        x(); // TODO: later",
            ).returncode
            == 0,
        )
        check(
            "a TODO word inside a string literal is not a debt comment",
            edit("src/Old.cs", "var a = 1;", 'var a = "TODO list";').returncode == 0,
        )
        check(
            "a real comment marker after code is still refused",
            edit("src/Old.cs", "var a = 1;", 'var a = "x"; // TODO list').returncode
            == 2,
        )

        check(
            "an added shortcut: with a limit and an upgrade trigger passes",
            edit(
                "src/Old.cs",
                "var a = 1;",
                "// shortcut: one node only, add a lock when we scale out",
            ).returncode
            == 0,
        )
        r = edit("src/Old.cs", "var a = 1;", "// shortcut: one node only")
        check(
            "an added shortcut: with no upgrade trigger is refused and the form is named",
            r.returncode == 2 and "<when to upgrade>" in r.stderr,
        )
        check(
            "the word shortcut: inside a string is not a marker",
            edit("src/Old.cs", "var a = 1;", 'var a = "shortcut: x";').returncode == 0,
        )
        check(
            "a shortcut: refusal is overridable with flowos-guard:allow",
            edit(
                "src/Old.cs", "var a = 1;", "// shortcut: one node flowos-guard:allow"
            ).returncode
            == 0,
        )

    print(f"{'FAILED' if failures else 'OK'}: {len(failures)} failure(s)")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
