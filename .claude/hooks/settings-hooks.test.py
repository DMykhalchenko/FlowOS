#!/usr/bin/env python3
"""The shape of the hook wiring in .claude/settings.json (flowos-ops#3062).

68 handlers had no `timeout`, so a hung `flowos`/`gh` call inside a guard held the whole session until the harness default (600 s),
and the handlers that only write a log ran in the foreground of every tool call. These checks keep the wiring from drifting back:
every handler has an explicit timeout, a guard is never async, and the write-only handlers are exactly the async ones.
"""

import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SETTINGS = json.loads((ROOT / ".claude" / "settings.json").read_text(encoding="utf-8"))
HOOKS = ROOT / ".claude" / "hooks"

failures = []


def check(name, ok):
    print(("  ✓ " if ok else "  ✗ ") + name)
    if not ok:
        failures.append(name)


def handlers():
    for event, blocks in SETTINGS["hooks"].items():
        for block in blocks:
            for handler in block["hooks"]:
                command = handler.get("command", "").replace(
                    "$CLAUDE_PROJECT_DIR/.claude/hooks/", ""
                )
                yield event, block.get("matcher", ""), command, handler


# Handlers that only write a log or a marker and print nothing the turn needs. skill-invoke-log, subagent-stop-log,
# instructions-loaded-log and the retro-nudge --record / commit-route / flowos-heartbeat writers decide nothing.
WRITE_ONLY = (
    "skill-invoke-log.sh",
    "subagent-stop-log.sh",
    "review-denied-log.sh",
    "instructions-loaded-log.sh",
    "retro-nudge.sh --record",
    "flowos-heartbeat.sh",
    "commit-route.sh",
    "tool-failure-log.sh",
)

all_handlers = list(handlers())
check("the wiring has handlers to check", len(all_handlers) > 60)

check(
    "every handler has an explicit integer timeout",
    all(
        isinstance(h.get("timeout"), int) and h["timeout"] > 0
        for _, _, _, h in all_handlers
    ),
)
check(
    "no timeout is longer than two minutes (the cloud setup is the longest)",
    all(h["timeout"] <= 120 for _, _, _, h in all_handlers),
)
check(
    "a PreToolUse guard has 5 to 30 seconds, and the ones that may refuse have at least 10",
    all(
        5 <= h["timeout"] <= 30
        for event, _, _, h in all_handlers
        if event == "PreToolUse"
    )
    and all(
        h["timeout"] >= 10
        for event, _, c, h in all_handlers
        if event == "PreToolUse"
        and c.startswith(
            (
                "block-push-main",
                "flowos-first-guard",
                "grant-check",
                "watch-gate",
                "board-gate",
                "core-guard",
                "flowos-edit-guard",
                "block-edit-on-main",
                "spawn-budget",
                "secret-guard",
                "danger-guard",
            )
        )
    ),
)
check(
    "a guard (PreToolUse) is never async: an async hook cannot block",
    not any(h.get("async") for event, _, _, h in all_handlers if event == "PreToolUse"),
)
check(
    "UserPromptSubmit hooks are never async (core-guard --prompt and grant-redeem decide)",
    not any(
        h.get("async") for event, _, _, h in all_handlers if event == "UserPromptSubmit"
    ),
)
async_commands = sorted(c for _, _, c, h in all_handlers if h.get("async"))
check(
    "the async handlers are exactly the write-only ones",
    all(any(c.startswith(w) for w in WRITE_ONLY) for c in async_commands)
    and all(
        h.get("async")
        for _, _, c, h in all_handlers
        if any(c.startswith(w) for w in WRITE_ONLY)
    ),
)
check(
    "board-gate-read stays synchronous: the next call may be the gated Edit",
    not any(
        h.get("async") for _, _, c, h in all_handlers if c.startswith("board-gate-read")
    ),
)


def timeout_of(prefix, event=None):
    return next(
        h["timeout"]
        for ev, _, c, h in all_handlers
        if c.startswith(prefix) and (event is None or ev == event)
    )


# A hook's own limit must be inside the harness timeout, or the harness kills it mid-answer and the guard fails open for the wrong reason.
def constant(file, pattern):
    m = re.search(pattern, (HOOKS / file).read_text(encoding="utf-8"))
    return float(m.group(1)) if m else None


for file, pattern, prefix in (
    ("grant-check.py", r'FLOWOS_GRANT_CHECK_TIMEOUT", "(\d+)"', "grant-check"),
    ("grant-redeem.py", r'FLOWOS_GRANT_REDEEM_TIMEOUT", "(\d+)"', "grant-redeem"),
    ("grant-key-issue.py", r'FLOWOS_GRANT_KEY_TIMEOUT", "(\d+)"', "grant-key-issue"),
):
    inner = constant(file, pattern)
    check(
        f"{prefix}: its own timeout ({inner:g} s) is inside the handler's ({timeout_of(prefix)} s)",
        inner is not None and inner < timeout_of(prefix),
    )
check(
    "block-push-main: git 5 s + gh 8 s fits its handler",
    13 <= timeout_of("block-push-main"),
)
check(
    "board-gate --pr-gate: `flowos issue get` 20 s fits its handler",
    constant("board-gate.py", r"timeout=(20)") < timeout_of("board-gate.sh --pr-gate"),
)
check(
    "session-bootstrap: the sum of its own timeouts (8+6+6+8+12) fits its handler",
    40 <= timeout_of("session-bootstrap.sh", "SessionStart"),
)

print("\nALL PASSED" if not failures else f"\n{len(failures)} FAILED")
sys.exit(1 if failures else 0)
