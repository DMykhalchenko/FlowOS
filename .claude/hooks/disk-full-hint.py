#!/usr/bin/env python3
# SPDX-License-Identifier: Apache-2.0
"""PostToolUseFailure — when a tool failed because the disk is full, say where the policy is (flowos-ops#3199).

A command that fails with «No space left on device» tells the agent what broke and nothing about what it may do about it: on 2026-11-28 the host went to 0 MB and a local
database row was left changed. When the failure text of a tool call names a full disk, this adds one line of context pointing at `docs/process/agent-host-disk-hygiene.md` —
what an agent may prune without asking (untagged images), what needs the owner (volumes, tagged images) and what is safe to delete and rebuild. It prints nothing for any other
failure. The text of the failing harness itself is not ours to change; this is the message the repository can put next to it.

Fail-open. It needs a few kilobytes of disk to run, and prints nothing if it cannot.
"""

import json
import re
import sys

DOC = "docs/process/agent-host-disk-hygiene.md"
FULL = re.compile(
    r"no space left on device|\bENOSPC\b|disk (is )?full|not enough space on the disk",
    re.IGNORECASE,
)


def message(payload):
    error = payload.get("error")
    if not isinstance(error, str) or not FULL.search(error):
        return None
    return (
        f"The disk is full ({DOC}). You may prune UNTAGGED images without asking (`podman image prune`); volumes and tagged images need the owner; the bin/ and obj/ of a project you are "
        "not working on are safe to delete and rebuild. Read `podman system df` and `df -h` before deleting anything."
    )


def main():
    try:
        payload = json.load(sys.stdin)
        if not isinstance(payload, dict):
            return 0
        text = message(payload)
        if text:
            print(
                json.dumps(
                    {
                        "hookSpecificOutput": {
                            "hookEventName": "PostToolUseFailure",
                            "additionalContext": text,
                        }
                    }
                )
            )
    except Exception:
        return 0
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except SystemExit:
        raise
    except BaseException:
        sys.exit(0)
