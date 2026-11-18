#!/usr/bin/env python3
"""Tests for watch-gate.py — the claim/close verbs need a readable `flowos msg watch`.

decide() takes the watch answer as an argument, so the policy is tested without processes; the
subprocess layer proves main() reads real stdin, stays open on garbage, and (since it runs under
no `claude` ancestor here) treats an unresolvable ancestry as "cannot tell", never as a refusal.
"""

import importlib.util
import json
import os
import pathlib
import subprocess
import sys

HOOK = pathlib.Path(__file__).with_name("watch-gate.py")
_spec = importlib.util.spec_from_file_location("watch_gate", HOOK)
wg = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(wg)

failures = []


def check(name, ok):
    print(("  ✓ " if ok else "  ✗ ") + name)
    if not ok:
        failures.append(name)


os.environ.pop("FLOWOS_WATCH_GATE_OFF", None)

for cmd in (
    "flowos issue start 12",
    "flowos issue finish 12",
    "flowos plan next --agent Brushka",
    "flowos pr open --issue 3",
    "FOO=1 flowos issue start 12 --repo a/b",
    "flowos --repo a/b issue start 12",
):
    check(f"refused without a watch: {cmd}", wg.decide(cmd, False)[0] == 2)
    check(f"allowed with a watch: {cmd}", wg.decide(cmd, True)[0] == 0)
    check(f"allowed when it cannot be told: {cmd}", wg.decide(cmd, None)[0] == 0)

for cmd in (
    "flowos msg watch --takeover",
    "flowos msg send hi",
    "flowos issue get 12",
    "flowos pr checks 5",
    "flowos status",
    "git status",
    'echo "flowos issue start 1"',
    "flowos issue 'unterminated",
):
    check(f"not gated: {cmd}", wg.decide(cmd, False)[0] == 0)

code, msg = wg.decide("flowos issue start 1", False)
check(
    "refusal names the Monitor call and the verb",
    "Monitor(" in msg and "issue start" in msg,
)
check(
    "leading override passes",
    wg.decide("FLOWOS_WATCH_GATE_OFF=1 flowos issue start 1", False)[0] == 0,
)
check(
    "an override later in the line does not pass",
    wg.decide("flowos issue start 1 FLOWOS_WATCH_GATE_OFF=1", False)[0] == 2,
)


def run(payload, env=None):
    e = {k: v for k, v in os.environ.items() if k != "CLAUDE_CODE_REMOTE"}
    e.update(env or {})
    return subprocess.run(
        [sys.executable, str(HOOK)],
        input=payload,
        capture_output=True,
        text=True,
        env=e,
    )


check("garbage stdin fails open", run("not json").returncode == 0)
check(
    "no claude ancestor here -> cannot tell -> open",
    run(json.dumps({"tool_input": {"command": "flowos issue start 1"}})).returncode
    == 0,
)
check(
    "cloud session is never gated",
    run(
        json.dumps({"tool_input": {"command": "flowos issue start 1"}}),
        {"CLAUDE_CODE_REMOTE": "true"},
    ).returncode
    == 0,
)

print("\nALL PASSED" if not failures else f"\n{len(failures)} FAILED")
sys.exit(1 if failures else 0)
