#!/usr/bin/env python3
"""Notification hook — route Claude Code notifications (permission-needed / "waiting for
your input" / idle) to the team Telegram chat via `flowos msg send`, so a remote operator
sees a blocked session without watching the terminal (#2256).

Suppression (#2328): a blocked session's state does not change between repeated
notification events for the same reason, so re-announcing it on every event is noise —
108 of 200 recent coordination-chat messages were `needs attention` pings. Sends are
gated by exponential backoff keyed on the message text: immediate on a state change
(different message), then 60s / 5m / 30m and capped thereafter for a state that persists.

Identity is SESSION-scoped, not host-scoped: the coordination chat identifies peers by
session name (AGENTS.md -> Telegram), and two sessions commonly run on one host, so the
label prefix is FLOWOS_SESSION_NAME (the session's own coordination name) if set, else
the hostname, plus a short session-id. The dedupe state file is per-session for the same
reason (one session's ping must never suppress another's).

Tagged with the `attention` topic (`-t attention`) so the coordination chat can be
filtered to leave peer dispatches/collision flags/alerts unobscured, per this task's DoD.

Fail-open by design: any failure path exits 0 and posts nothing — a notifier must never
break or stall the session.
"""

import hashlib
import json
import os
import subprocess
import sys
import time

# 60s, 5m, 30m; the last value caps every send after the third for a still-blocked state.
BACKOFF_SECONDS = (60, 300, 1800)

# FlowOS#3039: the backoff keyed on the MESSAGE TEXT, and Claude Code words the same state two
# ways — "needs your permission to use X" and "is waiting for your input". Alternating wordings
# therefore read as a state CHANGE on every event, which sends immediately and resets the counter
# to 1, so the ladder never reached even its first rung. Five pings in 45 minutes for a state that
# never changed once — by a session that was not blocked at all, it was working between turns.
#
# The fix is to classify ONCE into a closed set and key on the class. Adding the second literal to
# a list would be the trap: the next wording reopens the hole silently. An unrecognised message
# falls into IDLE, i.e. it fails QUIET — a notifier that cries wolf on an unknown string is the
# defect this issue is about, one wording later.
PERMISSION = "permission"
IDLE = "idle"

_PERMISSION_MARKERS = ("permission", "approve", "approval", "confirm")


def classify(message: str) -> str:
    """Which state this notification reports. Closed set; unknown wording is IDLE (quiet)."""
    lowered = message.lower()
    return PERMISSION if any(m in lowered for m in _PERMISSION_MARKERS) else IDLE


def backoff_for(kind: str):
    """IDLE is informational, PERMISSION is actionable, so they must not share a ladder.

    An idle notification fires whenever a turn ends and nothing has arrived yet — for a session
    driven by an event loop (a Monitor task, a background CI wait) that is the ordinary shape of
    working, not a person being kept waiting. Announce the first one, then back off hard.
    """
    return BACKOFF_SECONDS if kind == PERMISSION else (600, 1800, 3600)


def extract_message(payload: str) -> str:
    try:
        data = json.loads(payload)
    except Exception:
        return ""
    return (data.get("message") or "").strip()


def extract_session_id(payload: str) -> str:
    try:
        data = json.loads(payload)
    except Exception:
        return ""
    return (data.get("session_id") or "").strip()


def session_label(session_id: str) -> str:
    host = os.environ.get("FLOWOS_SESSION_NAME") or _hostname()
    sid8 = session_id[:8]
    return f"{host}/{sid8}" if sid8 else host


def _hostname() -> str:
    try:
        import socket

        return socket.gethostname()
    except Exception:
        return "session"


def state_path(session_id: str) -> str:
    tmpdir = os.environ.get("TMPDIR", "/tmp")
    return os.path.join(
        tmpdir, f"flowos-notify-attention-{session_id or 'nosid'}.state"
    )


def message_key(message: str) -> str:
    """FlowOS#3039: the key is the STATE, not the wording. Kept as a hash of the class so the
    on-disk state file format (key last_sent count) is unchanged and an in-flight state file from
    the previous version simply reads as a different key — one extra send, then the ladder holds.
    """
    return hashlib.sha1(classify(message).encode("utf-8", "ignore")).hexdigest()


def read_state(path: str):
    """Returns {"key", "last_sent", "count"} or None if absent/unparseable — never raises."""
    try:
        with open(path, encoding="utf-8") as f:
            parts = f.read().strip().split()
        if len(parts) != 3:
            return None
        key, last_sent, count = parts
        return {"key": key, "last_sent": int(last_sent), "count": int(count)}
    except Exception:
        return None


def write_state(path: str, key: str, last_sent: int, count: int) -> None:
    try:
        with open(path, "w", encoding="utf-8") as f:
            f.write(f"{key} {last_sent} {count}\n")
    except Exception:
        pass


def should_send(state, key: str, now: int, ladder=BACKOFF_SECONDS):
    """Pure decision function — no I/O, easy to test.

    Returns (send: bool, next_count: int). A None/mismatched state means the blocked
    state just changed (or this is the first notification): send immediately. Otherwise
    the same state persists — gate by exponential backoff since the last actual send.
    """
    if state is None or state["key"] != key:
        return True, 1
    count = state["count"]
    required_wait = ladder[min(count - 1, len(ladder) - 1)]
    if now - state["last_sent"] >= required_wait:
        return True, count + 1
    return False, count


def send_telegram(text: str) -> bool:
    try:
        result = subprocess.run(
            ["flowos", "msg", "send", text, "-t", "attention"],
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
            timeout=15,
        )
        return result.returncode == 0
    except Exception:
        return False


def send_blocked_heartbeat() -> None:
    """flowos-ops#554: a permission-prompt wait is the agent deliberately blocked on a
    human, not stuck — mark it in the daemon's agent registry so StuckAgentDetector (which
    only alerts on Status == "working") doesn't fire a false "⚡ підхопи" during a slow
    approval. The next ordinary tool-call heartbeat (flowos-heartbeat.py, PostToolUse)
    flips it back to "working" once the session resumes. Called on every notification
    event, independent of the Telegram send's own backoff — a suppressed chat ping must
    not also suppress the registry update, since the session is still genuinely blocked.
    Fail-open: never lets a heartbeat failure affect the notifier's own exit path.
    """
    try:
        subprocess.run(
            ["flowos", "agents", "heartbeat", "--status", "blocked"],
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
            timeout=15,
        )
    except Exception:
        pass


def main() -> int:
    payload = sys.stdin.read()
    msg = extract_message(payload)
    if not msg:
        return 0
    # The coordination chat is a shared team feed; say "Team" rather than the product name
    # in the forwarded notification ("Claude is waiting for your input" -> "Team is waiting …") (#2268).
    msg = msg.replace("Claude", "Team")

    # FlowOS#3039 deliberately does NOT change this, though it is the more serious half: this runs
    # on EVERY notification, before any backoff, so a session that is merely between turns is marked
    # `blocked` in the agent registry — and StuckAgentDetector only alerts on `working`, so a session
    # that genuinely wedges after a notification is never flagged. Making it conditional here would
    # just trade that for the false "⚡ підхопи" dispatches flowos-ops#554 fixed; the real answer is
    # for a `blocked` status to expire daemon-side, which is a different change in a different repo.
    # Tracked separately rather than half-fixed here.
    send_blocked_heartbeat()

    session_id = extract_session_id(payload)
    label = session_label(session_id)
    path = state_path(session_id)
    key = message_key(msg)
    now = int(time.time())

    kind = classify(msg)
    state = read_state(path)
    send, next_count = should_send(state, key, now, backoff_for(kind))
    if not send:
        return 0

    # "needs attention" is a claim about the session, and for an idle one it was false: a session
    # between turns is not waiting on anyone. Say what is actually true, so a reader can tell an
    # actionable prompt from a session with nothing to do (FlowOS#3039).
    text = (
        f"⌨️ {label} needs attention: {msg}"
        if kind == PERMISSION
        else f"💤 {label} is idle: {msg}"
    )
    # Write the dedupe slot only after a successful send, so a failed send doesn't
    # suppress a retry.
    if send_telegram(text):
        write_state(path, key, now, next_count)
    return 0


if __name__ == "__main__":
    # Belt-and-suspenders fail-open: main()'s own I/O is already guarded, but a notifier
    # must never break or stall the session on a truly unexpected error either.
    try:
        sys.exit(main())
    except Exception:
        sys.exit(0)
