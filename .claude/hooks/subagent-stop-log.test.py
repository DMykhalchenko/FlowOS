#!/usr/bin/env python3
"""Regression tests for subagent-stop-log.py. Run: python3 subagent-stop-log.test.py

Driven as real subprocesses (per #2545: the fail-open guard lives in `if __name__ ==
"__main__"`, which an import-based suite never reaches) against a throwaway TMPDIR, so
nothing touches the real /tmp and nothing here is idempotent-fragile across runs.
"""

import json
import os
import pathlib
import subprocess
import sys
import tempfile

HOOK = pathlib.Path(__file__).with_name("subagent-stop-log.py")


def run():
    failures = []
    total = [0]

    def check(name, cond):
        total[0] += 1
        print(f"  {'✓' if cond else '✗'} {name}")
        if not cond:
            failures.append(name)

    with tempfile.TemporaryDirectory() as tmp:
        env = dict(os.environ, TMPDIR=tmp)

        def hook(payload, extra_args=None):
            return subprocess.run(
                [sys.executable, str(HOOK), *(extra_args or [])],
                input=json.dumps(payload) if payload is not None else "",
                capture_output=True,
                text=True,
                env=env,
            )

        r = hook(
            {
                "session_id": "s1",
                "hook_event_name": "SubagentStop",
                "agent_type": "flowos-pr-reviewer",
                "agent_id": "abc123",
                "prompt_id": "p1",
            }
        )
        check("exits clean on a real SubagentStop event", r.returncode == 0)
        check("prints nothing — a measurement sink, not a reminder", r.stdout == "")

        log = pathlib.Path(tmp, "flowos-subagent-stops", "s1.jsonl")
        check("writes the session's subagent-stop log", log.is_file())
        rows = [json.loads(line) for line in log.read_text().splitlines()]
        check(
            "logs the agent_type and agent_id",
            len(rows) == 1
            and rows[0]["agent_type"] == "flowos-pr-reviewer"
            and rows[0]["agent_id"] == "abc123",
        )

        hook(
            {
                "session_id": "s1",
                "hook_event_name": "SubagentStop",
                "agent_type": "flowos-pr-reviewer",
            }
        )
        rows2 = [json.loads(line) for line in log.read_text().splitlines()]
        check("a second completion appends rather than overwrites", len(rows2) == 2)
        check(
            "a completion with no agent_id still logs, marked unknown/empty",
            rows2[1]["agent_id"] == ""
            and rows2[1]["agent_type"] == "flowos-pr-reviewer",
        )

        r2 = hook({"session_id": "s2", "hook_event_name": "SubagentStop"})
        check("a completion with no agent_type at all exits clean", r2.returncode == 0)
        rows3 = [
            json.loads(line)
            for line in pathlib.Path(tmp, "flowos-subagent-stops", "s2.jsonl")
            .read_text()
            .splitlines()
        ]
        check(
            "…and logs agent_type as 'unknown' rather than dropping the row",
            len(rows3) == 1 and rows3[0]["agent_type"] == "unknown",
        )

        r3 = subprocess.run(
            [sys.executable, str(HOOK)],
            input="{ not json",
            capture_output=True,
            text=True,
            env=env,
        )
        check("fail-open: malformed stdin -> exit 0", r3.returncode == 0)

        r4 = subprocess.run(
            [sys.executable, str(HOOK)],
            input="[1, 2, 3]",
            capture_output=True,
            text=True,
            env=env,
        )
        check(
            "fail-open: valid JSON that is not an object -> exit 0", r4.returncode == 0
        )

        # --report: purely observational, must never fail even with no log yet.
        env_empty = dict(os.environ, TMPDIR=tempfile.mkdtemp())
        r5 = subprocess.run(
            [sys.executable, str(HOOK), "--report"],
            capture_output=True,
            text=True,
            env=env_empty,
        )
        check("--report with no log yet exits clean", r5.returncode == 0)
        check(
            "--report with no log yet says so rather than claiming zero usage",
            "has not fired" in r5.stdout,
        )

        r6 = subprocess.run(
            [sys.executable, str(HOOK), "--report", "s1"],
            capture_output=True,
            text=True,
            env=env,
        )
        check("--report for a specific session exits clean", r6.returncode == 0)
        check(
            "--report counts stops by agent_type",
            "flowos-pr-reviewer" in r6.stdout and "2" in r6.stdout,
        )
        check(
            "--report scoped to s1 excludes s2's rows",
            "2 completion(s) over 1 session(s)" in r6.stdout,
        )

        r7 = subprocess.run(
            [sys.executable, str(HOOK), "--report"],
            capture_output=True,
            text=True,
            env=env,
        )
        check("--report across all sessions includes both s1 and s2", "3" in r7.stdout)

    print(f"\n{total[0] - len(failures)}/{total[0]} passed")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
