#!/usr/bin/env python3
"""Tests for scripts/tooling/debt-ledger.ps1 (#11206) — driven as a subprocess over a throwaway git repo."""

import subprocess
import sys
import tempfile
from pathlib import Path

SCRIPT = Path(__file__).resolve().parents[2] / "scripts" / "tooling" / "debt-ledger.ps1"


def run():
    failures = []

    def check(name, cond):
        print(f"  {'✓' if cond else '✗'} {name}")
        if not cond:
            failures.append(name)

    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        subprocess.run(["git", "init", "-q", str(root)], check=True)
        (root / "a.cs").write_text(
            "// TODO: tracked, see #12\n"
            "// TODO: nobody knows\n"
            "// shortcut: one node only, add a lock when we scale\n"
            "// shortcut: one node only\n"
            'var s = "shortcut: not a marker";\n'
            "// the obvious shortcut: skip it\n",
            encoding="utf-8",
        )
        subprocess.run(["git", "-C", str(root), "add", "."], check=True)

        def ledger(*extra):
            return subprocess.run(
                [
                    "pwsh",
                    "-NoProfile",
                    "-File",
                    str(SCRIPT),
                    "-RepoRoot",
                    str(root),
                    *extra,
                ],
                capture_output=True,
                text=True,
            )

        r = ledger()
        check("exit 0 without -Strict", r.returncode == 0)
        check(
            "lists each marker with its file and line",
            "a.cs" in r.stdout and "  2  TODO" in r.stdout,
        )
        check(
            "a TODO with an issue reference carries no tag", "  1  TODO  //" in r.stdout
        )
        check("a TODO without one is tagged no-ref", "2  TODO  [no-ref]" in r.stdout)
        check("a shortcut with a trigger is clean", "  3  shortcut  //" in r.stdout)
        check(
            "a shortcut without one is tagged no-trigger",
            "4  shortcut  [no-trigger]" in r.stdout,
        )
        check(
            "a string and prose mentioning shortcut: are not rows",
            "  5  " not in r.stdout and "  6  " not in r.stdout,
        )
        check(
            "the summary counts markers and tagged rows",
            "4 markers, 2 tagged" in r.stdout,
        )
        check(
            "-Strict exits 2 while a row is tagged", ledger("-Strict").returncode == 2
        )

    print(f"{'FAILED' if failures else 'OK'}: {len(failures)} failure(s)")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
