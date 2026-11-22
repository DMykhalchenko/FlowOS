#!/usr/bin/env python3
"""Tests for tool-failure-log.py — driven as a subprocess, so the fail-open guard in __main__ is reached (#2545)."""

import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path

HOOK = Path(__file__).with_name("tool-failure-log.py")


def run():
    failures = []

    def check(name, cond):
        print(f"  {'✓' if cond else '✗'} {name}")
        if not cond:
            failures.append(name)

    with tempfile.TemporaryDirectory() as tmp:

        def call(payload, args=(), raw=None):
            return subprocess.run(
                [sys.executable, str(HOOK), *args],
                input=raw if raw is not None else json.dumps(payload),
                capture_output=True,
                text=True,
                env={**os.environ, "TMPDIR": tmp},
            )

        def rows(session):
            path = Path(tmp, "flowos-tool-failures", f"{session}.jsonl")
            return (
                [json.loads(line) for line in path.read_text().splitlines()]
                if path.exists()
                else []
            )

        secret = "ghp_" + "A" * 36
        r = call(
            {
                "session_id": "sess0001-abcd",
                "tool_name": "Bash",
                "tool_input": {"command": f"git push -u origin HEAD --token {secret}"},
                "error": f"Exit code 128 token={secret}\nfatal: auth failed",
            }
        )
        check(
            "a failure writes nothing to stdout and exits 0",
            r.returncode == 0 and r.stdout == "",
        )
        row = rows("sess0001-abcd")[-1]
        check(
            "the row names the tool and the command FAMILY",
            row["tool"] == "Bash" and row["family"] == "git push",
        )
        check("the row holds 8 characters of the session", row["session"] == "sess0001")
        check(
            "the row has the first line of the error only",
            row["error"].startswith("Exit code 128") and "fatal" not in row["error"],
        )
        check(
            "the arguments never reach the log",
            "origin" not in json.dumps(row) and "--token" not in json.dumps(row),
        )
        check("a secret shape in the error is scrubbed", secret not in json.dumps(row))

        call(
            {
                "session_id": "s2",
                "tool_name": "Bash",
                "tool_input": {"command": "FOO=1 flowos pr checks 123"},
                "error": "e",
            }
        )
        call(
            {
                "session_id": "s2",
                "tool_name": "Bash",
                "tool_input": {"command": "dotnet test --no-build"},
                "error": "e",
            }
        )
        call(
            {
                "session_id": "s2",
                "tool_name": "Read",
                "tool_input": {"file_path": "/x"},
                "error": "File does not exist",
            }
        )
        call(
            {
                "session_id": "s2",
                "tool_name": "Bash",
                "tool_input": {"command": "./dev.ps1 ci"},
                "error": "e",
            }
        )
        families = [(r["tool"], r["family"]) for r in rows("s2")]
        check(
            "families: an env prefix is skipped, a non-Bash tool is named by the tool, a script by its name",
            families
            == [
                ("Bash", "flowos pr"),
                ("Bash", "dotnet test"),
                ("Read", "Read"),
                ("Bash", "dev.ps1"),
            ],
        )
        check(
            "a payload with no error or command still writes a row",
            call({"session_id": "s3", "tool_name": "Bash"}).returncode == 0
            and len(rows("s3")) == 1,
        )

        report = call(None, args=("--report", "s2"), raw="").stdout
        check(
            "--report counts by tool and family, and says per-hook failures are not observable",
            "Bash/dotnet test=1" in report and "per-hook" in report,
        )
        check("garbage stdin fails open", call(None, raw="not json").returncode == 0)
        check("a non-object payload fails open", call(None, raw="[1]").returncode == 0)

    print("OK" if not failures else f"FAILED: {len(failures)}", end=": ")
    print(f"{len(failures)} failure(s)")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
