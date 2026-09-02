#!/usr/bin/env python3
"""PostToolUse(*) hook — keep this session's daemon heartbeat fresh regardless of which tool
fires, so live non-`flowos` work (git/dotnet/ssh/podman/curl/raw CDP scripts — the normal shape
of debugging) never reads as an idle agent (flowos-ops#514).

The stuck-agent detector treats an agent stale if neither its heartbeat NOR its session has been
touched within a window (15 min) — and both of those are bumped only by an explicit `flowos`
CLI call. A session that is genuinely working but not calling `flowos` for 15-20+ minutes (a real,
common shape for live UI/infra debugging) goes stale and fires a false "ти застряг" ping to the
whole coordination chat — three times in one session, real incident, 2026-07-11.

This hook is the missing "any tool activity" signal #514 asks for: on every tool call (matcher
`.*`), if it has been more than HEARTBEAT_INTERVAL_SECONDS since the last one THIS session sent,
fire `flowos agents heartbeat` in the background (never waited on — a hook that blocks on every
single tool call would be a much worse regression than the bug it fixes) and record the send.

Fail-open and silent: no `flowos`/`python3`, a failed spawn, or any other trouble here must never
block, slow, or make noise about a tool call succeeding or failing for unrelated reasons.
"""

import json
import os
import subprocess
import sys
import time

HEARTBEAT_INTERVAL_SECONDS = 300  # well under the 15-minute stuck/live-session windows


def extract_session_id(payload: str) -> str:
    try:
        data = json.loads(payload)
    except Exception:
        return ""
    return (data.get("session_id") or "").strip()


def state_path(session_id: str) -> str:
    tmpdir = os.environ.get("TMPDIR", "/tmp")
    return os.path.join(tmpdir, f"flowos-heartbeat-{session_id or 'nosid'}.state")


def should_send(path: str, now: int) -> bool:
    try:
        with open(path, encoding="utf-8") as f:
            last_sent = int(f.read().strip())
    except Exception:
        return True  # no prior state — this is the first heartbeat for this session
    return now - last_sent >= HEARTBEAT_INTERVAL_SECONDS


def record_sent(path: str, now: int) -> None:
    try:
        with open(path, "w", encoding="utf-8") as f:
            f.write(str(now))
    except Exception:
        pass


def activity_path(session_id: str) -> str:
    tmpdir = os.environ.get("TMPDIR", "/tmp")
    return os.path.join(tmpdir, f"flowos-activity-{session_id or 'nosid'}.state")


def record_activity(session_id: str, now: int) -> None:
    """flowos-ops#1605: stamp EVERY tool call, outside the heartbeat throttle.

    `notify-attention` needs to know whether this session did anything between two idle
    notifications (~60s apart), and the throttled state file above cannot answer that: it
    is deliberately only refreshed every HEARTBEAT_INTERVAL_SECONDS, so a busy session and
    a parked one look identical through it for up to five minutes. One small local write
    per tool call is the cost; no process is spawned, so the fire-and-forget latency
    argument for throttling the daemon call does not apply here.
    """
    try:
        with open(activity_path(session_id), "w", encoding="utf-8") as f:
            f.write(str(now))
    except Exception:
        pass


def spawn_heartbeat() -> None:
    try:
        subprocess.Popen(
            ["flowos", "agents", "heartbeat"],
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
            stdin=subprocess.DEVNULL,
            start_new_session=True,
        )
    except Exception:
        pass


def main() -> int:
    payload = sys.stdin.read()
    session_id = extract_session_id(payload)
    path = state_path(session_id)
    now = int(time.time())
    record_activity(session_id, now)

    if not should_send(path, now):
        return 0

    # Record BEFORE spawning: a burst of tool calls inside the same throttle window must not each
    # see a stale state file and each spawn their own heartbeat process.
    record_sent(path, now)
    spawn_heartbeat()
    return 0


if __name__ == "__main__":
    sys.exit(main())
