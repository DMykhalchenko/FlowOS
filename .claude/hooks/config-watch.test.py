#!/usr/bin/env python3
"""Tests for config-watch.py — driven as a subprocess, so the fail-open guard in __main__ is reached (#2545)."""

import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path

HOOK = Path(__file__).with_name("config-watch.py")
GUARD = Path(__file__).with_name("core-guard.py")


def run():
    failures = []

    def check(name, cond):
        print(f"  {'✓' if cond else '✗'} {name}")
        if not cond:
            failures.append(name)

    with tempfile.TemporaryDirectory() as tmp:

        def hook(payload, raw=None, args=(), **env_extra):
            env = {**os.environ, "TMPDIR": tmp, **env_extra}
            if "FLOWOS_CONFIG_WATCH" not in env_extra:
                env.pop("FLOWOS_CONFIG_WATCH", None)
            data = raw if raw is not None else json.dumps(payload)
            return subprocess.run(
                [sys.executable, str(HOOK), *args],
                input=data,
                capture_output=True,
                text=True,
                env=env,
            )

        change = {
            "session_id": "abcdef0123456789",
            "hook_event_name": "ConfigChange",
            "source": "project_settings",
            "file_path": "/repo/.claude/settings.json",
        }

        r = hook(change)
        message = json.loads(r.stdout)["systemMessage"] if r.stdout.strip() else ""
        check("warn (default): exit 0", r.returncode == 0)
        check(
            "warn: one line to the user naming the source and the file",
            "project_settings" in message and "settings.json" in message,
        )
        log = Path(tmp, "flowos-config-watch", "log.jsonl").read_text()
        row = json.loads(log.splitlines()[-1])
        check(
            "the log row holds source, file name, 8 characters of the session",
            row["source"] == "project_settings"
            and row["file"] == "settings.json"
            and row["session"] == "abcdef01"
            and row["blocked"] is False,
        )
        check("the log never holds the path or a file's content", "/repo/" not in log)

        r = hook(change, FLOWOS_CONFIG_WATCH="block")
        check("block mode refuses the change (exit 2)", r.returncode == 2)
        check(
            "block: the reason names the source, the file and the switch",
            "project_settings" in r.stderr and "FLOWOS_CONFIG_WATCH=block" in r.stderr,
        )
        check(
            "block: the refusal is logged as blocked",
            json.loads(
                Path(tmp, "flowos-config-watch", "log.jsonl")
                .read_text()
                .splitlines()[-1]
            )["blocked"]
            is True,
        )
        check(
            "the switch is read case- and space-insensitively",
            hook(change, FLOWOS_CONFIG_WATCH=" BLOCK ").returncode == 2,
        )
        check(
            "any other value of the switch stays warn",
            hook(change, FLOWOS_CONFIG_WATCH="1").returncode == 0
            and hook(change, FLOWOS_CONFIG_WATCH="off").returncode == 0,
        )
        check(
            "a policy_settings change is never blocked (a hook cannot block it)",
            hook(
                {**change, "source": "policy_settings"}, FLOWOS_CONFIG_WATCH="block"
            ).returncode
            == 0,
        )
        check(
            "a skills change is surfaced",
            "skills"
            in json.loads(
                hook(
                    {
                        **change,
                        "source": "skills",
                        "file_path": "/r/.claude/skills/x/SKILL.md",
                    }
                ).stdout
            )["systemMessage"],
        )

        # The owner's core-edit:ok (core-guard's own grant) means the owner asked for edits: not blocked.
        grant_env = {**os.environ, "TMPDIR": tmp, "CLAUDE_PROJECT_DIR": tmp}
        subprocess.run(
            [sys.executable, str(GUARD), "--prompt"],
            input=json.dumps(
                {"session_id": "owner-session", "prompt": "go on\ncore-edit:ok"}
            ),
            capture_output=True,
            text=True,
            env=grant_env,
        )
        check(
            "block mode passes while the owner's core-edit:ok is open for that session",
            hook(
                {**change, "session_id": "owner-session"}, FLOWOS_CONFIG_WATCH="block"
            ).returncode
            == 0,
        )
        check(
            "…and still blocks another session",
            hook(
                {**change, "session_id": "someone-else"}, FLOWOS_CONFIG_WATCH="block"
            ).returncode
            == 2,
        )

        check("garbage stdin fails open", hook(None, raw="not json").returncode == 0)
        check(
            "a non-object payload fails open", hook(None, raw="[1,2]").returncode == 0
        )
        check("an empty payload does not crash", hook({}).returncode == 0)

        report = hook(None, raw="", args=("--report",)).stdout
        check(
            "--report counts by source and says how many were blocked",
            "project_settings=" in report and "blocked=" in report,
        )

    print("OK" if not failures else f"FAILED: {len(failures)}", end=": ")
    print(f"{len(failures)} failure(s)")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
