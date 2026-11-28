#!/usr/bin/env python3
# SPDX-License-Identifier: Apache-2.0
"""One SessionStart line when the working volume is nearly full (flowos-ops#3199).

On 2026-11-28 an agent host went to 0 MB free mid-session: every shell command failed and a local database row was left changed. Nothing had said the disk was
filling, so nobody pruned. This prints ONE line when the free space on the volume of the working directory is under `FLOWOS_DISK_WARN_GB` (default 10) and
nothing when it is not, naming the policy (`docs/process/agent-host-disk-hygiene.md`) that says what an agent may prune without asking.

Silent by design when the space is fine, and fail-open: `df` missing or unreadable prints nothing, because an unreadable disk is not a full one.
`--free-kb N` is the test seam (the free space instead of `df`'s).
"""

import os
import subprocess
import sys

DEFAULT_WARN_GB = 10
DOC = "docs/process/agent-host-disk-hygiene.md"


def measure(path):
    """(free_kb, used_percent) of the volume holding `path`, or None."""
    try:
        out = subprocess.run(
            ["df", "-Pk", path], capture_output=True, text=True, timeout=5
        ).stdout.splitlines()
        cols = out[-1].split()
        return int(cols[3]), int(cols[4].rstrip("%"))
    except Exception:
        return None


def line(free_kb, used_percent, warn_gb):
    if free_kb >= warn_gb * 1024 * 1024:
        return ""
    free = (
        f"{free_kb / 1024 / 1024:.1f} GB"
        if free_kb >= 1024 * 1024
        else f"{free_kb // 1024} MB"
    )
    used = f", {used_percent}% used" if used_percent is not None else ""
    return (
        f"  ⚠ disk: {free} free on the working volume{used} (under {warn_gb} GB). At 0 every shell command fails. "
        f"What you may prune without asking, what needs the owner, what is safe to delete and rebuild: {DOC}. Start with `podman system df` and `df -h`, not a blanket prune."
    )


def main(argv):
    try:
        warn = int(os.environ.get("FLOWOS_DISK_WARN_GB") or DEFAULT_WARN_GB)
        if "--free-kb" in argv:
            free_kb, used = int(argv[argv.index("--free-kb") + 1]), None
        else:
            measured = measure(os.environ.get("CLAUDE_PROJECT_DIR") or os.getcwd())
            if measured is None:
                return 0
            free_kb, used = measured
        text = line(free_kb, used, warn)
        if text:
            print(text)
    except Exception:
        return 0
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
