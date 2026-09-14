#!/usr/bin/env python3
"""PostToolUse(Skill) hook — record which skill this session invoked, feeding
compact-skill-guard.py's PreCompact check (FlowOS#5646, follow-up from #5633).

compact-skill-guard.py can only warn that an invoked skill is about to lose content at
compaction if it knows which skills are actually loaded into this session's context —
and that is not observable from PreCompact's own payload (it names the session, not what
the session has invoked). So this hook is the one thing that watches the Skill tool fire
and writes it down, session-scoped, for the guard to read later.

Logging only: prints nothing. A PostToolUse hook's plain stdout never reaches the agent
anyway (#2545) and this hook has nothing for the agent to hear — it is a measurement
sink, not a reminder. Fail-open: a measurement must never cost a session.
"""

import json
import sys
from datetime import datetime, timezone

import compact_guard_state as cgs


def record(payload: dict) -> None:
    session = str(payload.get("session_id") or "unknown")
    ti = payload.get("tool_input") or {}
    skill = ti.get("skill")
    if not skill:
        return
    path = cgs.invoked_log_path(session)
    path.parent.mkdir(parents=True, exist_ok=True)
    row = {
        "at": datetime.now(timezone.utc).isoformat(timespec="seconds"),
        "skill": skill,
    }
    with path.open("a", encoding="utf-8") as fh:
        fh.write(json.dumps(row, ensure_ascii=False) + "\n")


def main() -> int:
    try:
        payload = json.load(sys.stdin)
    except (json.JSONDecodeError, ValueError):
        return 0
    if not isinstance(payload, dict):
        return 0
    record(payload)
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception:
        # Fail-open, deliberately broad: this hook measures, and a measurement that can
        # break a session is worse than no measurement.
        sys.exit(0)
