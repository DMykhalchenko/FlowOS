#!/usr/bin/env python3
"""Notification hook — route Claude Code notifications (waiting for confirmation / waiting for a
task / waiting for an answer) to the team chat (Slack, via the daemon) with `flowos msg send`, so a
remote operator sees a blocked session without watching the terminal (#2256).

Suppression (#2328): a blocked session's state does not change between repeated
notification events for the same reason, so re-announcing it on every event is noise —
108 of 200 recent coordination-chat messages were `needs attention` pings. Sends are
gated by exponential backoff keyed on the message text: immediate on a state change
(different message), then 60s / 5m / 30m and capped thereafter for a state that persists.

Identity is SESSION-scoped, not host-scoped: the coordination chat identifies peers by
session name (AGENTS.md -> Team chat), and two sessions commonly run on one host, so the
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
from pathlib import Path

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
#
# FlowOS#6489: Claude Code's own "waiting for your input" wording is itself a closed set of TWO
# operator-relevant states wearing one sentence — a turn that ended with nothing queued and no
# question outstanding ("waiting for a task", free) vs. a turn blocked on an AskUserQuestion (or
# similar) the human hasn't answered yet ("waiting for an answer", actionable). No field in the
# Notification payload says which (payload carries only message + session_id — see
# extract_message/extract_session_id below); the two are worded identically by Claude Code. The
# signal that DOES distinguish them lives in the session transcript, not the payload: read the
# transcript's last recorded turn (same lookup model-tier-suggest.py already uses for its own
# session_id -> transcript_path resolution) and check whether it is an assistant turn that ends in
# an unanswered AskUserQuestion tool call. See resolve_idle_kind() below. Unreadable/missing
# transcript fails open to IDLE_TASK — today's pre-existing behavior — rather than guessing
# actionable, keeping the same "unknown fails quiet" discipline on this second axis.
PERMISSION = "permission"
IDLE_TASK = "idle_task"
IDLE_ANSWER = "idle_answer"

_PERMISSION_MARKERS = ("permission", "approve", "approval", "confirm")


def classify(message: str) -> str:
    """Wording-level split: PERMISSION, or IDLE-shaped (everything else, closed-set default).

    This alone cannot tell "waiting for a task" from "waiting for an answer" — both are worded
    identically by Claude Code — so it returns the pre-flowos-ops#6489 2-way answer. Callers that
    need the full 3-state kind use final_kind(), which resolves the IDLE half via the transcript.
    """
    lowered = message.lower()
    return PERMISSION if any(m in lowered for m in _PERMISSION_MARKERS) else IDLE_TASK


def _find_transcript(session_id: str):
    """Mirrors model-tier-suggest.py's own session_id -> transcript_path resolution —
    the Notification payload carries no transcript_path, only session_id."""
    root = Path(
        os.environ.get("CLAUDE_PROJECTS_DIR", os.path.expanduser("~/.claude/projects"))
    )
    try:
        return next(root.rglob(f"{session_id}.jsonl"), None)
    except Exception:
        return None


def _last_transcript_record(transcript_path):
    last = None
    try:
        with open(transcript_path, encoding="utf-8", errors="replace") as fh:
            for line in fh:
                line = line.strip()
                if not line:
                    continue
                try:
                    last = json.loads(line)
                except (ValueError, TypeError):
                    continue
    except Exception:
        return None
    return last


def is_pending_ask_user_question(record) -> bool:
    """True if `record` is an assistant turn whose content includes an AskUserQuestion tool
    call. Pure and testable on a bare dict, independent of any file I/O.

    An assistant turn always ends on its tool_use block (the API turn cannot continue past an
    unresolved tool call), so checking for the block's presence in the LAST recorded turn is
    equivalent to checking it is the pending, not-yet-answered one — once the human answers, the
    next transcript record is the tool_result/user turn carrying the reply, and the assistant
    turn that follows it is no longer the last record.
    """
    if not isinstance(record, dict):
        return False
    msg = record.get("message")
    if not isinstance(msg, dict) or msg.get("role") != "assistant":
        return False
    content = msg.get("content")
    if not isinstance(content, list):
        return False
    return any(
        isinstance(block, dict)
        and block.get("type") == "tool_use"
        and block.get("name") == "AskUserQuestion"
        for block in content
    )


def resolve_idle_kind(session_id: str) -> str:
    """IDLE_ANSWER if the transcript's last recorded turn is an unanswered AskUserQuestion call,
    else IDLE_TASK. Fails open to IDLE_TASK on any lookup/read failure — see the fail-open note
    above final_kind() usage: an unreadable transcript must degrade to the pre-existing
    behavior, never to the more alarming class.
    """
    transcript = _find_transcript(session_id)
    if transcript is None:
        return IDLE_TASK
    return (
        IDLE_ANSWER
        if is_pending_ask_user_question(_last_transcript_record(transcript))
        else IDLE_TASK
    )


def final_kind(message: str, session_id: str) -> str:
    """The full 3-state classification: PERMISSION, IDLE_TASK, or IDLE_ANSWER."""
    base = classify(message)
    return base if base == PERMISSION else resolve_idle_kind(session_id)


def backoff_for(kind: str):
    """IDLE_TASK is informational; PERMISSION and IDLE_ANSWER are both actionable — a person is
    genuinely wanted in both, so they share a ladder and must not share IDLE_TASK's.

    An idle-task notification fires whenever a turn ends with nothing queued and nothing asked —
    for a session driven by an event loop (a Monitor task, a background CI wait) that is the
    ordinary shape of working, not a person being kept waiting. Announce the first one, then back
    off hard. An idle-answer notification means a person really is being waited on, exactly like
    PERMISSION, so it gets the same fast ladder.
    """
    return BACKOFF_SECONDS if kind in (PERMISSION, IDLE_ANSWER) else (600, 1800, 3600)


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


def activity_path(session_id: str) -> str:
    """flowos-ops#1605: written by flowos-heartbeat.py on EVERY tool call, unthrottled.

    Deliberately not the heartbeat's own state file, which records the last daemon call
    and is throttled to 300s — a 300s-coarse stamp cannot distinguish a session that made
    a tool call since the last notification from one that did not, which is the entire
    question here.
    """
    tmpdir = os.environ.get("TMPDIR", "/tmp")
    return os.path.join(tmpdir, f"flowos-activity-{session_id or 'nosid'}.state")


def read_activity(session_id: str) -> int:
    """Unix time of this session's last tool call, or 0 if unknown — never raises.

    0 is the FAIL-OPEN value on purpose: an unknown activity time can never be newer than
    the previous notification, so the idle ladder behaves exactly as it did before this
    signal existed. A notifier that goes silent because a stamp file is missing would be a
    worse defect than the noise it was fixing.
    """
    try:
        with open(activity_path(session_id), encoding="utf-8") as f:
            return int(f.read().strip())
    except Exception:
        return 0


def message_key(kind: str) -> str:
    """FlowOS#3039: the key is the STATE, not the wording. Kept as a hash of the class so the
    on-disk state file format (key last_sent count) is unchanged and an in-flight state file from
    the previous version simply reads as a different key — one extra send, then the ladder holds.

    Takes the already-resolved kind (PERMISSION/IDLE_TASK/IDLE_ANSWER) rather than re-deriving it
    from the message, since resolving IDLE_TASK vs IDLE_ANSWER needs the session's transcript
    (see final_kind()) — re-deriving here would mean a second, redundant transcript read.
    """
    return hashlib.sha1(kind.encode("utf-8", "ignore")).hexdigest()


def read_state(path: str):
    """Returns {"key", "last_sent", "count", "activity"} or None — never raises.

    Accepts BOTH the 3-field format written before flowos-ops#1605 and the 4-field one
    written since. A legacy file reads as activity 0, which is the same fail-open value
    read_activity() uses, so an in-flight state file from the previous version degrades to
    the old behaviour rather than being discarded.
    """
    try:
        with open(path, encoding="utf-8") as f:
            parts = f.read().strip().split()
        if len(parts) == 3:
            key, last_sent, count = parts
            activity = "0"
        elif len(parts) == 4:
            key, last_sent, count, activity = parts
        else:
            return None
        return {
            "key": key,
            "last_sent": int(last_sent),
            "count": int(count),
            "activity": int(activity),
        }
    except Exception:
        return None


def write_state(
    path: str, key: str, last_sent: int, count: int, activity: int = 0
) -> None:
    try:
        with open(path, "w", encoding="utf-8") as f:
            f.write(f"{key} {last_sent} {count} {activity}\n")
    except Exception:
        pass


def should_send(
    state, key: str, now: int, ladder=BACKOFF_SECONDS, activity=0, confirm=False
):
    """Pure decision function — no I/O, easy to test.

    Returns (send: bool, next_count: int). A None/mismatched state means the blocked
    state just changed (or this is the first notification): send immediately. Otherwise
    the same state persists — gate by exponential backoff since the last actual send.

    `confirm` (flowos-ops#1605) applies to the IDLE_TASK class only and answers a question the
    notification text cannot: Claude Code emits "waiting for your input" when the MAIN LOOP
    has been at the prompt for ~60s, which is also true of a session whose main loop is
    parked while background subagents and Monitor tasks keep working. Those two are
    indistinguishable from one event — but not from two. So an idle-task state is announced only
    after a SECOND notification confirms no tool call happened in between:

      * first idle event → record a baseline (count 0), send nothing;
      * activity advanced since that baseline → the session was working, not waiting:
        stay silent and re-baseline;
      * activity unchanged → genuinely parked: send, then the usual ladder.

    The cost is one notification interval (~60s) of latency on a genuinely idle-task session,
    paid by the INFORMATIONAL class only. PERMISSION and IDLE_ANSWER both pass confirm=False
    and fire immediately, because both are actionable and a person is really waiting
    (flowos-ops#6489).
    """
    if state is None or state["key"] != key:
        return (False, 0) if confirm else (True, 1)
    count = state["count"]
    if confirm and activity > state["activity"]:
        return False, 0
    if count == 0:
        return True, 1
    required_wait = ladder[min(count - 1, len(ladder) - 1)]
    if now - state["last_sent"] >= required_wait:
        return True, count + 1
    return False, count


def send_chat(text: str) -> bool:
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
    event, independent of the chat send's own backoff — a suppressed chat ping must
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
    now = int(time.time())

    # flowos-ops#6489: the wording alone is a closed 2-way set (PERMISSION vs IDLE-shaped); which
    # of the two IDLE sub-states this is needs the session transcript, so the full kind can only
    # be resolved here, once, and reused for the key/backoff/text below.
    kind = final_kind(msg, session_id)
    key = message_key(kind)
    state = read_state(path)
    activity = read_activity(session_id)
    # confirm (flowos-ops#1605) applies to IDLE_TASK only: that is the class a busy session
    # driven by background subagents/Monitor tasks can produce with nobody actually waiting.
    # IDLE_ANSWER means a person is genuinely expected to answer, same as PERMISSION, so both
    # fire immediately on the first event.
    send, next_count = should_send(
        state, key, now, backoff_for(kind), activity, confirm=(kind == IDLE_TASK)
    )

    # The state file is now written on EVERY event, not only after a send: the baseline and
    # the moving activity stamp are what the next event compares against, so skipping the
    # write on a suppressed event would leave the confirmation gate with nothing to read.
    same_state = state is not None and state["key"] == key
    if not send:
        write_state(
            path, key, state["last_sent"] if same_state else now, next_count, activity
        )
        return 0

    # "needs attention" is a claim about the session, and for an idle-task one it was false: a
    # session between turns is not waiting on anyone. Say what is actually true, so a reader can
    # tell an actionable prompt (PERMISSION or IDLE_ANSWER) from a session with nothing to do
    # (FlowOS#3039, extended by flowos-ops#6489's three-way split).
    if kind == PERMISSION:
        text = f"⌨️ {label} needs attention: {msg}"
    elif kind == IDLE_ANSWER:
        text = f"❓ {label} is waiting for an answer: {msg}"
    else:
        text = f"💤 {label} is idle: {msg}"
    # Write the dedupe slot only after a successful send, so a failed send doesn't
    # suppress a retry — but record the activity stamp either way, since it describes the
    # session and not the send.
    if send_chat(text):
        write_state(path, key, now, next_count, activity)
    else:
        write_state(
            path,
            key,
            state["last_sent"] if same_state else now,
            state["count"] if same_state else 0,
            activity,
        )
    return 0


if __name__ == "__main__":
    # Belt-and-suspenders fail-open: main()'s own I/O is already guarded, but a notifier
    # must never break or stall the session on a truly unexpected error either.
    try:
        sys.exit(main())
    except Exception:
        sys.exit(0)
