#!/usr/bin/env python3
"""Tests for the author-time TIME-003 rule of flowos-edit-guard.py (flowos-ops#2888) — driven as subprocesses (#2545)."""

import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

GUARD = Path(__file__).with_name("flowos-edit-guard.py")
REPO = Path(__file__).resolve().parents[2]
DETECTOR_REL = "tests/Architecture/FlowOS.Tests.Architecture/WallClockReadDetector.txt"


def run():
    failures = []

    def check(name, cond):
        print(f"  {'✓' if cond else '✗'} {name}")
        if not cond:
            failures.append(name)

    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        (root / Path(DETECTOR_REL).parent).mkdir(parents=True)
        shutil.copy(REPO / DETECTOR_REL, root / DETECTOR_REL)
        (root / "tests/Unit/Foo").mkdir(parents=True)
        (root / "src/Web/Pages").mkdir(parents=True)
        existing = root / "tests/Unit/Foo/FooTests.cs"
        existing.write_text("var a = DateTime.UtcNow;\nvar b = 1;\n", encoding="utf-8")

        def call(tool_input, **env):
            e = {**os.environ, "CLAUDE_PROJECT_DIR": str(root), **env}
            for k, v in list(env.items()):
                if v is None:
                    e.pop(k, None)
            return subprocess.run(
                [sys.executable, str(GUARD)],
                input=json.dumps({"tool_input": tool_input}),
                capture_output=True,
                text=True,
                env=e,
            )

        def edit(rel, old, new, **extra):
            return call(
                {
                    "file_path": str(root / rel),
                    "old_string": old,
                    "new_string": new,
                    **extra,
                }
            )

        def write(rel, content):
            return call({"file_path": str(root / rel), "content": content})

        r = edit(
            "tests/Unit/Foo/FooTests.cs", "var b = 1;", "var b = DateTimeOffset.UtcNow;"
        )
        check(
            "an Edit that adds a read to a test is refused (exit 2)", r.returncode == 2
        )
        check(
            "the refusal names the remedy and the rule file",
            "TimeProvider" in r.stderr
            and "FakeTimeProvider" in r.stderr
            and "StudioTime" in r.stderr
            and "time-and-clocks.md" in r.stderr
            and "TIME-003" in r.stderr,
        )
        check(
            "an Edit that REPLACES a read with a read keeps the count and passes",
            edit(
                "tests/Unit/Foo/FooTests.cs",
                "var a = DateTime.UtcNow;",
                "var a = DateTimeOffset.Now;",
            ).returncode
            == 0,
        )
        check(
            "an Edit that removes a read passes",
            edit(
                "tests/Unit/Foo/FooTests.cs",
                "var a = DateTime.UtcNow;",
                "var a = fake.GetUtcNow();",
            ).returncode
            == 0,
        )
        check(
            "a // comment line is not a read",
            edit(
                "tests/Unit/Foo/FooTests.cs",
                "var b = 1;",
                "// we avoid DateTime.UtcNow here\nvar b = 1;",
            ).returncode
            == 0,
        )
        check(
            "a new file with a read is refused",
            write("tests/Unit/Foo/NewTests.cs", "var n = DateTime.Today;").returncode
            == 2,
        )
        check(
            "a Write over a file that keeps its count passes",
            write(
                "tests/Unit/Foo/FooTests.cs", "var a = DateTime.UtcNow;\nvar c = 2;\n"
            ).returncode
            == 0,
        )
        check(
            "a Write that raises the count is refused",
            write(
                "tests/Unit/Foo/FooTests.cs",
                "var a = DateTime.UtcNow;\nvar c = DateTime.Now;\n",
            ).returncode
            == 2,
        )
        check(
            "the mask covers src and .razor too",
            edit(
                "src/Web/Pages/P.razor", "x", "@{ var t = DateTime.UtcNow; }"
            ).returncode
            == 2,
        )
        check(
            "outside the mask (docs, js) it is silent",
            write("docs/x.md", "DateTime.UtcNow").returncode == 0
            and write("src/Web/wwwroot/app.js", "DateTime.UtcNow").returncode == 0,
        )
        check(
            "skip: bin and obj are silent",
            write("src/Web/bin/Debug/G.cs", "DateTime.UtcNow").returncode == 0
            and write("tests/Unit/obj/G.cs", "DateTime.UtcNow").returncode == 0,
        )
        check(
            "an exempt file (the guard's own text) is silent",
            write(
                "tests/Architecture/FlowOS.Tests.Architecture/WallClockReadGuardTests.cs",
                "DateTime.UtcNow",
            ).returncode
            == 0,
        )
        (root / "src" / "Note.cs").write_text(
            "// note: foo\nvar x = 1;\n", encoding="utf-8"
        )
        check(
            "a slice from the middle of a // comment line stays a comment (review of #11033)",
            edit("src/Note.cs", "note: foo", "note: DateTime.UtcNow").returncode == 0,
        )
        check(
            "the same words on a code line are still refused",
            edit("src/Note.cs", "var x = 1;", "var x = DateTime.UtcNow;").returncode
            == 2,
        )
        (root / "src" / "Multi.cs").write_text("a(); a();\n", encoding="utf-8")
        check(
            "replace_all multiplies by the occurrences it replaces",
            edit("src/Multi.cs", "a()", "DateTime.UtcNow", replace_all=True).returncode
            == 2,
        )

        # --- overrides and fail-open
        check(
            "the flowos-guard:allow marker passes it",
            edit(
                "tests/Unit/Foo/FooTests.cs",
                "var b = 1;",
                "var b = DateTime.UtcNow; // flowos-guard:allow deliberate",
            ).returncode
            == 0,
        )
        check(
            "FLOWOS_GUARD_OFF=1 passes it",
            edit(
                "tests/Unit/Foo/FooTests.cs",
                "var b = 1;",
                "var b = DateTime.UtcNow;",
            ).returncode
            == 2
            and call(
                {
                    "file_path": str(root / "tests/Unit/Foo/FooTests.cs"),
                    "old_string": "var b = 1;",
                    "new_string": "var b = DateTime.UtcNow;",
                },
                FLOWOS_GUARD_OFF="1",
            ).returncode
            == 0,
        )
        (root / DETECTOR_REL).unlink()
        check(
            "an unreadable detector file blocks nothing (fail-open)",
            edit(
                "tests/Unit/Foo/FooTests.cs", "var b = 1;", "var b = DateTime.UtcNow;"
            ).returncode
            == 0,
        )

    # --- the mask and its samples, checked with Python's regex engine — the third engine beside .NET and PowerShell
    lines = [
        ln.rstrip("\n")
        for ln in (REPO / DETECTOR_REL).read_text(encoding="utf-8").splitlines()
        if ln and not ln.startswith("#")
    ]
    scope = re.compile(next(ln[7:] for ln in lines if ln.startswith("scope: ")))
    skips = [re.compile(ln[6:]) for ln in lines if ln.startswith("skip: ")]
    samples = [ln[8:].split(" ") for ln in lines if ln.startswith("sample: ")]
    check("the detector file has samples", len(samples) >= 6)
    wrong = [
        p
        for p, verdict in samples
        if (bool(scope.search(p)) and not any(s.search(p) for s in skips))
        != (verdict == "in")
    ]
    check(
        "the mask classifies every sample the same way here as in .NET and PowerShell",
        not wrong,
    )

    print(f"{'FAILED' if failures else 'OK'}: {len(failures)} failure(s)")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
