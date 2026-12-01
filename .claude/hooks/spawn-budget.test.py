#!/usr/bin/env python3
"""Tests for spawn-budget.py — driven as a subprocess, so the fail-open guard in __main__ is reached (#2545)."""

import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parent))
import spawn_budget_limits as limits  # noqa: E402

HOOK = Path(__file__).with_name("spawn-budget.py")


def run():
    failures = []

    def check(name, cond):
        print(f"  {'✓' if cond else '✗'} {name}")
        if not cond:
            failures.append(name)

    with tempfile.TemporaryDirectory() as tmp:

        def spawn(session="s1", tool="Agent", raw=None, **env_extra):
            env = {**os.environ, "TMPDIR": tmp, **env_extra}
            for k in ("FLOWOS_SPAWN_ASK_AT", "FLOWOS_SPAWN_DENY_AT"):
                if k not in env_extra:
                    env.pop(k, None)
            data = (
                raw
                if raw is not None
                else json.dumps(
                    {"session_id": session, "tool_name": tool, "tool_input": {}}
                )
            )
            return subprocess.run(
                [sys.executable, str(HOOK)],
                input=data,
                capture_output=True,
                text=True,
                env=env,
            )

        def decision(r):
            if not r.stdout.strip():
                return None
            return json.loads(r.stdout)["hookSpecificOutput"]["permissionDecision"]

        results = [decision(spawn("a")) for _ in range(limits.DENY_AT + 1)]
        check(
            "below the first threshold every spawn is silent",
            all(d is None for d in results[: limits.ASK_AT - 1]),
        )
        check(
            "from ASK_AT the spawn asks",
            results[limits.ASK_AT - 1] == "ask"
            and all(
                d == "ask" for d in results[limits.ASK_AT - 1 : limits.DENY_AT - 1]
            ),
        )
        check(
            "from DENY_AT the spawn is refused",
            results[limits.DENY_AT - 1] == "deny" and results[limits.DENY_AT] == "deny",
        )
        r = spawn("a")
        text = json.loads(r.stdout)["hookSpecificOutput"]["permissionDecisionReason"]
        check(
            "the reason names the count and the way out",
            str(limits.DENY_AT + 2) in text and "FLOWOS_SPAWN_DENY_AT" in text,
        )
        check(
            "the count is per session: another session starts at one",
            spawn("b").stdout.strip() == "",
        )
        check(
            "a tool that is not a spawn is not counted",
            all(
                spawn("c", tool="Bash").stdout.strip() == ""
                for _ in range(limits.DENY_AT + 3)
            )
            and spawn("c").stdout.strip() == "",
        )
        check(
            "the older tool name `Task` counts as a spawn",
            [decision(spawn("d", tool="Task")) for _ in range(limits.ASK_AT)][-1]
            == "ask",
        )
        check(
            "the thresholds can be lowered by the environment of the launcher",
            decision(spawn("e", FLOWOS_SPAWN_ASK_AT="1")) == "ask"
            and decision(spawn("f", FLOWOS_SPAWN_ASK_AT="1", FLOWOS_SPAWN_DENY_AT="1"))
            == "deny",
        )
        check(
            "an unreadable override falls back to the constants",
            spawn("g", FLOWOS_SPAWN_ASK_AT="lots").stdout.strip() == "",
        )
        check("garbage stdin fails open", spawn(raw="not json").returncode == 0)
        check("a non-object payload fails open", spawn(raw="[1]").returncode == 0)
        check(
            "every call exits 0: a refusal is the JSON decision, never a crash",
            spawn("a").returncode == 0,
        )
        report = subprocess.run(
            [sys.executable, str(HOOK), "--report"],
            capture_output=True,
            text=True,
            env={**os.environ, "TMPDIR": tmp},
        ).stdout
        check(
            "--report says how many sessions and the highest count",
            "session(s)" in report and "highest count" in report,
        )

    print("OK" if not failures else f"FAILED: {len(failures)}", end=": ")
    print(f"{len(failures)} failure(s)")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
