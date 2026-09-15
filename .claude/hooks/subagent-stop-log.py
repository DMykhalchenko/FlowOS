#!/usr/bin/env python3
"""SubagentStop hook — record every subagent completion as an observed event.

FlowOS#5647, follow-up from #5633: this project delegates substantively to 9
`.claude/agents/*.md` subagents, and the only existing signal about a subagent's liveness is
the stuck-detector (`flowos-heartbeat.py` / the daemon's `agent.stuck` / `agent.subagent_stalled`
alerts) — which INFERS a problem from the ABSENCE of activity within a window. That is a
different, and narrower, claim than this hook makes: the stuck-detector can say "nothing has
been heard from this agent for N minutes", but it cannot say "this subagent finished, and here
is when" — a subagent that completes normally and a parent session that simply hasn't checked in
look identical to it. This hook does not replace the stuck-detector or change its thresholds; it
adds the one thing absence-based inference cannot produce: a positive record that a subagent
actually stopped.

SubagentStop is purely observational (code.claude.com/docs/en/sub-agents.md — hooks on this
event cannot block a subagent from starting or stopping), so there is nothing to gate here.
Logging only: prints nothing to the transcript. A PostToolUse hook's plain stdout never reaches
the agent (#2545) and SubagentStop cannot return `additionalContext` either — this hook has
nothing for the agent to hear, only a record for `--report` to read back later.

Fail-open, deliberately broad: a measurement must never cost a session.
"""

import json
import os
import sys
from datetime import datetime, timezone
from pathlib import Path


def log_dir() -> Path:
    base = os.environ.get("TMPDIR", "/tmp")
    return Path(base) / "flowos-subagent-stops"


def record(payload: dict) -> None:
    session = str(payload.get("session_id") or "unknown")
    row = {
        "at": datetime.now(timezone.utc).isoformat(timespec="seconds"),
        "session": session,
        # Both undocumented-optional per code.claude.com/docs/en/hooks.md — a subagent launched
        # without a named .claude/agents/*.md type (e.g. plain "general-purpose") may omit either.
        "agent_type": payload.get("agent_type") or "unknown",
        "agent_id": payload.get("agent_id") or "",
        "prompt_id": payload.get("prompt_id") or "",
    }
    d = log_dir()
    d.mkdir(parents=True, exist_ok=True)
    with (d / f"{session}.jsonl").open("a", encoding="utf-8") as fh:
        fh.write(json.dumps(row, ensure_ascii=False) + "\n")


def report(session: str | None) -> int:
    d = log_dir()
    files = sorted(d.glob("*.jsonl")) if d.is_dir() else []
    if session:
        files = [f for f in files if f.stem == session]

    if not files:
        print("subagent-stop-log: no log yet — the hook has not fired in any session.")
        print(
            "That is a finding about the HOOK, not about subagent usage. Check it is wired"
        )
        print("in .claude/settings.json under a SubagentStop block.")
        return 0

    rows = []
    for f in files:
        for line in f.read_text(encoding="utf-8", errors="replace").splitlines():
            try:
                rows.append(json.loads(line))
            except json.JSONDecodeError:
                continue

    counts: dict[str, int] = {}
    for r in rows:
        key = r.get("agent_type", "unknown")
        counts[key] = counts.get(key, 0) + 1
    unknown = sum(1 for r in rows if not r.get("agent_id"))

    print(
        f"subagent-stop-log — {len(rows)} completion(s) over {len(files)} session(s)\n"
    )
    print(f"  {'stops':>6}  agent_type")
    for agent_type, n in sorted(counts.items(), key=lambda kv: -kv[1]):
        print(f"  {n:>6}  {agent_type}")
    print(
        f"\n  {unknown}/{len(rows)} carried no agent_id — undocumented and apparently not"
        " always present; treat agent_type + timing as the reliable correlation key."
    )
    return 0


def main() -> int:
    if "--report" in sys.argv:
        args = [a for a in sys.argv[1:] if a != "--report"]
        return report(args[0] if args else None)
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
