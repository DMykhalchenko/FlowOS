#!/usr/bin/env python3
"""PreToolUse(Agent) — a budget on how many subagents one session spawns (flowos-ops#3061).

A subagent is a whole model session billed to the same account, and nothing counted them: a loop or a confused plan could start dozens,
each reading the project's instructions again. This counts `Agent` calls per session and, past two thresholds (`spawn_budget_limits.py`, the only
place they are written), asks the person first and then refuses. Idea source: `subagent-spawn-cap` in karanb192/claude-code-hooks (MIT), ported.

  below ASK_AT        silent
  ASK_AT … DENY_AT-1  `permissionDecision: ask` with the count, so a person decides whether the next spawn is wanted
  DENY_AT and over    `permissionDecision: deny` with the count and the way out

State `$TMPDIR/flowos-spawn-budget/<session>.json` (a count, never a prompt). `--report` prints sessions and the highest count seen.
Fail-open throughout: an unreadable state or payload never blocks a spawn. Not async: it decides.
"""

import json
import os
import re
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import spawn_budget_limits as limits  # noqa: E402

HOOK_NAME = "flowos-spawn-budget"


def state_dir():
    return os.path.join(os.environ.get("TMPDIR", "/tmp"), HOOK_NAME)


def state_path(session):
    safe = re.sub(r"[^A-Za-z0-9_.-]", "_", session or "unknown")
    return os.path.join(state_dir(), f"{safe}.json")


def number(name, default):
    try:
        return int(os.environ.get(name, default))
    except (TypeError, ValueError):
        return default


def bump(session):
    """The count after this spawn. Not atomic across two spawns in the same instant, which only ever under-counts by one."""
    path = state_path(session)
    try:
        with open(path, encoding="utf-8") as fh:
            count = int(json.load(fh).get("count", 0))
    except (OSError, ValueError, TypeError):
        count = 0
    count += 1
    try:
        os.makedirs(state_dir(), exist_ok=True)
        with open(path, "w", encoding="utf-8") as fh:
            json.dump({"count": count}, fh)
    except OSError:
        pass
    return count


def verdict(count, ask_at, deny_at):
    """(decision, reason) for the `count`-th spawn of a session; decision is None below the first threshold."""
    if count >= deny_at:
        return (
            "deny",
            f"spawn-budget: this session has started {count} subagents (the limit is {deny_at}). "
            "Each is a full model session billed to the account. Finish with what was returned, or ask the person to raise "
            "FLOWOS_SPAWN_DENY_AT for the next session (flowos-ops#3061).",
        )
    if count >= ask_at:
        return (
            "ask",
            f"spawn-budget: this is subagent number {count} of this session (it asks from {ask_at}, refuses from {deny_at}). "
            "Is another one wanted, or is the work better done here?",
        )
    return None, ""


def main(argv=None):
    argv = argv if argv is not None else sys.argv
    if len(argv) > 1 and argv[1] == "--report":
        try:
            counts = []
            for name in os.listdir(state_dir()):
                with open(os.path.join(state_dir(), name), encoding="utf-8") as fh:
                    counts.append(int(json.load(fh).get("count", 0)))
        except (OSError, ValueError, TypeError):
            counts = []
        print(
            f"spawn-budget: {len(counts)} session(s); highest count {max(counts, default=0)}; "
            f"ask at {limits.ASK_AT}, deny at {limits.DENY_AT}"
        )
        return 0
    try:
        payload = json.load(sys.stdin)
    except Exception:
        return 0
    if (
        not isinstance(payload, dict)
        or payload.get("tool_name") not in limits.TOOL_NAMES
    ):
        return 0
    count = bump(str(payload.get("session_id") or ""))
    decision, reason = verdict(
        count,
        number("FLOWOS_SPAWN_ASK_AT", limits.ASK_AT),
        number("FLOWOS_SPAWN_DENY_AT", limits.DENY_AT),
    )
    if decision is None:
        return 0
    print(
        json.dumps(
            {
                "hookSpecificOutput": {
                    "hookEventName": "PreToolUse",
                    "permissionDecision": decision,
                    "permissionDecisionReason": reason,
                }
            },
            ensure_ascii=False,
        )
    )
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except SystemExit:
        raise
    except BaseException:
        sys.exit(0)
