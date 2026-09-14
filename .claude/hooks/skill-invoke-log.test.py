#!/usr/bin/env python3
"""Regression tests for skill-invoke-log.py. Run: python3 skill-invoke-log.test.py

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

HOOK = pathlib.Path(__file__).with_name("skill-invoke-log.py")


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

        def hook(payload):
            return subprocess.run(
                [sys.executable, str(HOOK)],
                input=json.dumps(payload),
                capture_output=True,
                text=True,
                env=env,
            )

        r = hook({"session_id": "s1", "tool_input": {"skill": "verify"}})
        check("exits clean on a real Skill invocation", r.returncode == 0)
        check("prints nothing — a measurement sink, not a reminder", r.stdout == "")

        log = pathlib.Path(tmp, "flowos-skills-invoked", "s1.jsonl")
        check("writes the session's invoked-skill log", log.is_file())
        rows = [json.loads(line) for line in log.read_text().splitlines()]
        check(
            "logs the invoked skill name",
            len(rows) == 1 and rows[0]["skill"] == "verify",
        )

        hook({"session_id": "s1", "tool_input": {"skill": "frontend-ux"}})
        rows2 = [json.loads(line) for line in log.read_text().splitlines()]
        check(
            "a second invocation appends rather than overwrites",
            {r["skill"] for r in rows2} == {"verify", "frontend-ux"},
        )

        r2 = hook({"session_id": "s2", "tool_input": {}})
        check("a Skill call with no skill field exits clean", r2.returncode == 0)
        check(
            "…and writes no log file for that session",
            not pathlib.Path(tmp, "flowos-skills-invoked", "s2.jsonl").exists(),
        )

        r3 = subprocess.run(
            [sys.executable, str(HOOK)],
            input="{ not json",
            capture_output=True,
            text=True,
            env=env,
        )
        check("fail-open: malformed stdin → exit 0", r3.returncode == 0)

        r4 = subprocess.run(
            [sys.executable, str(HOOK)],
            input="[1, 2, 3]",
            capture_output=True,
            text=True,
            env=env,
        )
        check(
            "fail-open: valid JSON that is not an object → exit 0", r4.returncode == 0
        )

        # Cross-check against the shared reader compact-skill-guard.py will use.
        sys.path.insert(0, str(HOOK.parent))
        import compact_guard_state as cgs

        prev_tmp = os.environ.get("TMPDIR")
        os.environ["TMPDIR"] = tmp
        try:
            check(
                "compact_guard_state.invoked_skills reads back what this hook wrote",
                cgs.invoked_skills("s1") == {"verify", "frontend-ux"},
            )
        finally:
            if prev_tmp is None:
                os.environ.pop("TMPDIR", None)
            else:
                os.environ["TMPDIR"] = prev_tmp

    print(f"\n{total[0] - len(failures)}/{total[0]} passed")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
