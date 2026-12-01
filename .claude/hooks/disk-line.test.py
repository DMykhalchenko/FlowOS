#!/usr/bin/env python3
# SPDX-License-Identifier: Apache-2.0
"""Tests for disk-line.py and disk-full-hint.py (flowos-ops#3199) — both driven as subprocesses, so the fail-open guards are reached."""

import json
import os
import subprocess
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
failures = []


def check(name, ok):
    print(("  ✓ " if ok else "  ✗ ") + name)
    if not ok:
        failures.append(name)


def line(*args, **env):
    return subprocess.run(
        [sys.executable, str(HERE / "disk-line.py"), *args],
        capture_output=True,
        text=True,
        env={**os.environ, **env},
    )


def hint(payload):
    return subprocess.run(
        [sys.executable, str(HERE / "disk-full-hint.py")],
        input=payload if isinstance(payload, str) else json.dumps(payload),
        capture_output=True,
        text=True,
    )


GB = 1024 * 1024
r = line("--free-kb", str(4 * GB))
check(
    "under 10 GB: one line, naming the free space and the policy",
    r.returncode == 0
    and r.stdout.count("\n") == 1
    and "4.0 GB free" in r.stdout
    and "agent-host-disk-hygiene.md" in r.stdout,
)
check("exactly at the limit: silent", line("--free-kb", str(10 * GB)).stdout == "")
check("above the limit: silent", line("--free-kb", str(80 * GB)).stdout == "")
check(
    "just under the limit speaks",
    "9.9 GB" in line("--free-kb", str(int(9.9 * GB))).stdout,
)
check(
    "under 1 GB is said in MB",
    "512 MB free" in line("--free-kb", str(512 * 1024)).stdout,
)
check(
    "the limit is FLOWOS_DISK_WARN_GB",
    line("--free-kb", str(4 * GB), FLOWOS_DISK_WARN_GB="2").stdout == ""
    and "under 20 GB"
    in line("--free-kb", str(4 * GB), FLOWOS_DISK_WARN_GB="20").stdout,
)
check(
    "a garbage limit fails open",
    line("--free-kb", str(4 * GB), FLOWOS_DISK_WARN_GB="x").returncode == 0,
)
real = line()
check(
    "a real run exits 0 and prints at most one line",
    real.returncode == 0 and real.stdout.count("\n") <= 1,
)
check(
    "an unreadable volume prints nothing",
    line(CLAUDE_PROJECT_DIR="/no/such/dir/at/all").stdout == "",
)

r = hint(
    {"tool_name": "Bash", "error": "tar: x: Cannot write: No space left on device"}
)
out = json.loads(r.stdout) if r.stdout else {}
text = out.get("hookSpecificOutput", {}).get("additionalContext", "")
check(
    "a full-disk failure gets one line of context pointing at the policy",
    r.returncode == 0
    and out.get("hookSpecificOutput", {}).get("hookEventName") == "PostToolUseFailure"
    and "agent-host-disk-hygiene.md" in text
    and "UNTAGGED" in text,
)
check(
    "ENOSPC is read as a full disk",
    "agent-host-disk-hygiene.md" in hint({"error": "write ENOSPC"}).stdout,
)
check(
    "another failure prints nothing",
    hint({"tool_name": "Bash", "error": "exit 1: file not found"}).stdout == "",
)
check("a failure with no text prints nothing", hint({"tool_name": "Bash"}).stdout == "")
for label, raw in (("garbage", "not json"), ("a list", "[1]"), ("empty", "{}")):
    check(f"{label} stdin fails open", hint(raw).returncode == 0)

print("\nALL PASSED" if not failures else f"\n{len(failures)} FAILED")
sys.exit(1 if failures else 0)
