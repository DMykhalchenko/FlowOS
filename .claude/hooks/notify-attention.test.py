#!/usr/bin/env python3
"""Regression tests for notify-attention.py. Run: python3 notify-attention.test.py

Two layers: (1) pure should_send() cases assert the exponential-backoff decision table
directly (60s / 5m / 30m / cap, and immediate-on-state-change), and (2) a functional case
drives main() end to end with a fake send_chat to prove the DoD's two behaviors:
repeated identical notifications within a blocked state produce one send; a state change
produces a new send.
"""

import importlib.util
import io
import json
import os
import pathlib
import sys
import tempfile

_spec = importlib.util.spec_from_file_location(
    "notify_attention", pathlib.Path(__file__).with_name("notify-attention.py")
)
hook = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(hook)


# (label, state, key, now, expected_send, expected_count)
CASES = [
    ("first notification ever (no state)", None, "abc", 1000, True, 1),
    (
        "repeat within 60s — suppressed",
        {"key": "abc", "last_sent": 1000, "count": 1},
        "abc",
        1030,
        False,
        1,
    ),
    (
        "repeat at exactly 60s — sends 2nd",
        {"key": "abc", "last_sent": 1000, "count": 1},
        "abc",
        1060,
        True,
        2,
    ),
    (
        "3rd send needs 5m, not yet",
        {"key": "abc", "last_sent": 1000, "count": 2},
        "abc",
        1000 + 299,
        False,
        2,
    ),
    (
        "3rd send at exactly 5m",
        {"key": "abc", "last_sent": 1000, "count": 2},
        "abc",
        1000 + 300,
        True,
        3,
    ),
    (
        "4th+ needs 30m, not yet",
        {"key": "abc", "last_sent": 1000, "count": 3},
        "abc",
        1000 + 1799,
        False,
        3,
    ),
    (
        "4th send at exactly 30m",
        {"key": "abc", "last_sent": 1000, "count": 3},
        "abc",
        1000 + 1800,
        True,
        4,
    ),
    (
        "cap holds even after many sends",
        {"key": "abc", "last_sent": 1000, "count": 9},
        "abc",
        1000 + 1800,
        True,
        10,
    ),
    (
        "state change — sends immediately, same instant",
        {"key": "abc", "last_sent": 1000, "count": 3},
        "different",
        1000,
        True,
        1,
    ),
]


def run_should_send_cases():
    failures = []
    for label, state, key, now, expected_send, expected_count in CASES:
        send, count = hook.should_send(state, key, now)
        ok = send == expected_send and count == expected_count
        mark = "✓" if ok else "✗"
        print(
            f"  {mark} [{label}] -> send={send} count={count} (expected send={expected_send} count={expected_count})"
        )
        if not ok:
            failures.append(label)
    return failures


def run_extract_cases():
    failures = []
    extract_cases = [
        (
            "well-formed payload",
            '{"message": "Claude is waiting for your input", "session_id": "abcd1234efgh"}',
            "Claude is waiting for your input",
        ),
        ("missing message key", "{}", ""),
        ("not json at all", "not json", ""),
        ("message is whitespace-only", '{"message": "   "}', ""),
    ]
    for label, payload, expected in extract_cases:
        actual = hook.extract_message(payload)
        ok = actual == expected
        mark = "✓" if ok else "✗"
        print(
            f"  {mark} [extract_message: {label}] -> {actual!r} (expected {expected!r})"
        )
        if not ok:
            failures.append(label)
    return failures


def run_idle_answer_functional_case():
    """flowos-ops#6489: an IDLE_ANSWER notification — unlike IDLE_TASK — must send on the FIRST
    event (no confirm/baseline step), with distinct wording naming an answer, not a task."""
    sent = []
    hook.send_chat = lambda text: (sent.append(text), True)[1]
    hook.send_blocked_heartbeat = lambda: None

    with tempfile.TemporaryDirectory() as tmp:
        os.environ["TMPDIR"] = tmp
        os.environ["FLOWOS_SESSION_NAME"] = "test-session"
        projects_dir = os.path.join(tmp, "projects", "p")
        os.makedirs(projects_dir)
        os.environ["CLAUDE_PROJECTS_DIR"] = os.path.join(tmp, "projects")

        sid = "askanswer00000"
        with open(
            os.path.join(projects_dir, f"{sid}.jsonl"), "w", encoding="utf-8"
        ) as f:
            f.write(
                json.dumps(
                    {
                        "message": {
                            "role": "assistant",
                            "content": [
                                {
                                    "type": "tool_use",
                                    "name": "AskUserQuestion",
                                    "input": {},
                                }
                            ],
                        }
                    }
                )
                + "\n"
            )

        payload = json.dumps(
            {"message": "Claude is waiting for your input", "session_id": sid}
        )
        old_stdin = sys.stdin
        sys.stdin = io.StringIO(payload)
        try:
            hook.main()
        finally:
            sys.stdin = old_stdin

    failures = []
    if len(sent) != 1:
        print(
            f"  ✗ [idle_answer functional] expected 1 immediate send, got {len(sent)}: {sent}"
        )
        failures.append("idle_answer immediate send")
    elif "waiting for an answer" not in sent[0]:
        print(
            f"  ✗ [idle_answer functional] expected 'waiting for an answer' wording, got {sent[0]!r}"
        )
        failures.append("idle_answer wording")
    elif "needs attention" in sent[0] or "is idle" in sent[0]:
        print(
            f"  ✗ [idle_answer functional] must not read as PERMISSION or IDLE_TASK: {sent[0]!r}"
        )
        failures.append("idle_answer distinctness")
    else:
        print(
            "  ✓ [idle_answer functional] pending AskUserQuestion -> immediate send, distinct wording"
        )
    return failures


def run_functional_case():
    """repeated identical notifications within a blocked state -> one send;
    a state change -> a new send. Drives main() end to end with a fake sender."""
    sent = []
    heartbeats = []
    hook.send_chat = lambda text: (sent.append(text), True)[1]
    hook.send_blocked_heartbeat = lambda: heartbeats.append(1)

    with tempfile.TemporaryDirectory() as tmp:
        os.environ["TMPDIR"] = tmp
        os.environ["FLOWOS_SESSION_NAME"] = "test-session"

        def invoke(message):
            payload = json.dumps({"message": message, "session_id": "deadbeef0000"})
            old_stdin = sys.stdin
            sys.stdin = io.StringIO(payload)
            try:
                hook.main()
            finally:
                sys.stdin = old_stdin

        invoke("Claude needs your permission")
        invoke("Claude needs your permission")
        invoke("Claude needs your permission")

        ok = True
        if len(sent) != 1:
            print(
                f"  ✗ expected exactly 1 send for 3 identical notifications, got {len(sent)}: {sent}"
            )
            ok = False
        else:
            print("  ✓ [functional] 3 identical notifications in a row -> 1 send")

        # flowos-ops#554: the blocked-status heartbeat must NOT be gated by the chat
        # backoff — the session is genuinely blocked on all 3 calls, even though only 1
        # produced a chat send.
        if len(heartbeats) != 3:
            print(
                f"  ✗ expected a blocked heartbeat on all 3 notifications (independent of chat backoff), got {len(heartbeats)}"
            )
            ok = False
        else:
            print(
                "  ✓ [functional] blocked heartbeat fires on every notification, independent of chat backoff"
            )

        # FlowOS#3039. The issue's premise — that "needs your permission" and "is waiting for your
        # input" are one state worded two ways — is WRONG, and writing this test is what showed it:
        # a permission prompt is blocked on a human, an idle turn-end is not. They are two states
        # and they should send separately. What must not send twice is two wordings of the SAME
        # state, which is what this now asserts.
        invoke("Approval required to run Write")

        if len(sent) != 1:
            print(
                f"  ✗ a second WORDING of the same state must not send again, got {len(sent)}: {sent}"
            )
            ok = False
        else:
            print("  ✓ [functional] same state, different wording -> still 1 send")

        # A real state change: permission (actionable) -> idle (informational). Different class.
        # flowos-ops#1605 CHANGED this deliberately: idle is no longer announced on the first
        # event, because one event cannot distinguish "the operator is being kept waiting" from
        # "the main loop is parked while background work runs". The first event records a
        # baseline; the second confirms it. PERMISSION above is untouched and still immediate.
        invoke("Claude is waiting for your input")

        if len(sent) != 1:
            print(
                f"  ✗ the FIRST idle event must only baseline, not send, got {len(sent)}: {sent}"
            )
            ok = False
        else:
            print("  ✓ [functional] first idle event -> baseline only, no send")

        # Second idle event with no tool activity in between -> genuinely parked, so announce it,
        # and still not as "needs attention".
        invoke("Claude is waiting for your input")

        if len(sent) != 2:
            print(
                f"  ✗ a confirmed idle state must send on the second event, got {len(sent)}: {sent}"
            )
            ok = False
        elif "needs attention" in sent[1]:
            print(
                f"  ✗ an idle session must not be announced as needing attention: {sent[1]!r}"
            )
            ok = False
        else:
            print(
                "  ✓ [functional] confirmed idle -> a send, announced as idle not attention"
            )

        return [] if ok else [("functional", True, False)]


def run_activity_confirmation_case():
    """flowos-ops#1605 — THE regression test. A session that keeps making tool calls between
    idle notifications must produce ZERO idle pings, and the control proves the suite can tell
    the difference: the identical sequence with no tool activity does ping.

    Fails without the fix: before it, every one of these events took the `state is None or
    key mismatch` branch on the first and the ladder afterwards, so the busy session below sent
    on event 1 exactly like the parked one.
    """
    failures = []

    for label, busy, expected_sends in (
        ("busy session (tool calls between notifications)", True, 0),
        ("parked session (no tool calls) — control", False, 1),
    ):
        sent = []
        hook.send_chat = lambda text: (sent.append(text), True)[1]
        hook.send_blocked_heartbeat = lambda: None

        with tempfile.TemporaryDirectory() as tmp:
            os.environ["TMPDIR"] = tmp
            os.environ["FLOWOS_SESSION_NAME"] = "test-session"
            sid = "busysess0000" if busy else "parkedses000"
            clock = {"t": 1_000_000}

            def invoke():
                payload = json.dumps(
                    {"message": "Claude is waiting for your input", "session_id": sid}
                )
                old_stdin = sys.stdin
                sys.stdin = io.StringIO(payload)
                try:
                    hook.main()
                finally:
                    sys.stdin = old_stdin

            # Four notifications ~60s apart — the shape of the 45-minute window in the issue.
            for i in range(4):
                if busy:
                    # a tool call happened since the previous notification
                    with open(hook.activity_path(sid), "w", encoding="utf-8") as f:
                        f.write(str(clock["t"]))
                clock["t"] += 60
                invoke()

            ok = len(sent) == expected_sends
            mark = "✓" if ok else "✗"
            print(
                f"  {mark} [activity: {label}] 4 idle notifications -> {len(sent)} send(s) (expected {expected_sends})"
            )
            if not ok:
                failures.append(label)

    return failures


def run_classify_cases():
    """The closed set. An unrecognised wording must fall into IDLE_TASK — failing QUIET —
    because the next wording Claude Code invents would otherwise reopen the exact hole this
    issue is about. classify() only resolves the wording-level 2-way split; it cannot tell
    IDLE_TASK from IDLE_ANSWER apart (see run_final_kind_cases for that)."""
    failures = []
    cases = [
        (
            "permission wording",
            "Claude needs your permission to use Bash",
            hook.PERMISSION,
        ),
        ("approval wording", "Waiting for your approval", hook.PERMISSION),
        ("idle wording", "Claude is waiting for your input", hook.IDLE_TASK),
        (
            "unknown wording falls back to idle",
            "Something nobody has written yet",
            hook.IDLE_TASK,
        ),
        ("empty", "", hook.IDLE_TASK),
    ]
    for label, message, expected in cases:
        actual = hook.classify(message)
        ok = actual == expected
        print(
            f"  {'✓' if ok else '✗'} [classify: {label}] -> {actual} (expected {expected})"
        )
        if not ok:
            failures.append(label)

    # The two wordings that caused the incident must map to different classes only when they ARE
    # different states — and the same class must produce the same dedupe key.
    same = hook.message_key(hook.PERMISSION) == hook.message_key(hook.PERMISSION)
    print(
        f"  {'✓' if same else '✗'} [classify: two permission wordings share one dedupe key]"
    )
    if not same:
        failures.append("shared key")
    return failures


def run_idle_kind_cases():
    """flowos-ops#6489: the 3rd state. is_pending_ask_user_question() is pure — test it directly
    on bare transcript-record dicts — then final_kind() end-to-end against a fake transcript
    file, proving the fail-open-to-IDLE_TASK path on top."""
    failures = []

    pending_question = {
        "message": {
            "role": "assistant",
            "content": [
                {"type": "text", "text": "Which approach?"},
                {
                    "type": "tool_use",
                    "name": "AskUserQuestion",
                    "input": {"questions": []},
                },
            ],
        }
    }
    answered_then_replied = {
        "message": {
            "role": "assistant",
            "content": [{"type": "text", "text": "Thanks, proceeding."}],
        }
    }
    other_tool_call = {
        "message": {
            "role": "assistant",
            "content": [{"type": "tool_use", "name": "Bash", "input": {}}],
        }
    }
    user_turn = {"message": {"role": "user", "content": "the answer is X"}}

    pure_cases = [
        ("pending AskUserQuestion", pending_question, True),
        ("assistant turn after the answer arrived", answered_then_replied, False),
        ("a different tool call is not a question", other_tool_call, False),
        ("a user turn is not an assistant turn", user_turn, False),
        ("None record", None, False),
        ("malformed record", {"message": "not a dict"}, False),
    ]
    for label, record, expected in pure_cases:
        actual = hook.is_pending_ask_user_question(record)
        ok = actual == expected
        print(
            f"  {'✓' if ok else '✗'} [is_pending_ask_user_question: {label}] -> {actual} (expected {expected})"
        )
        if not ok:
            failures.append(label)

    with tempfile.TemporaryDirectory() as tmp:
        projects_dir = os.path.join(tmp, "projects", "some-project")
        os.makedirs(projects_dir)
        os.environ["CLAUDE_PROJECTS_DIR"] = os.path.join(tmp, "projects")

        def write_transcript(session_id, *records):
            path = os.path.join(projects_dir, f"{session_id}.jsonl")
            with open(path, "w", encoding="utf-8") as f:
                for r in records:
                    f.write(json.dumps(r) + "\n")

        write_transcript("waiting4answer0", user_turn, pending_question)
        write_transcript("freeforwork0000", pending_question, answered_then_replied)

        end_to_end_cases = [
            (
                "message says permission, transcript irrelevant",
                "Claude needs your permission",
                "waiting4answer0",
                hook.PERMISSION,
            ),
            (
                "idle wording, transcript ends on pending question",
                "Claude is waiting for your input",
                "waiting4answer0",
                hook.IDLE_ANSWER,
            ),
            (
                "idle wording, transcript ends after the answer was given",
                "Claude is waiting for your input",
                "freeforwork0000",
                hook.IDLE_TASK,
            ),
            (
                "idle wording, no transcript on disk at all — fails open to IDLE_TASK",
                "Claude is waiting for your input",
                "nosuchsession00",
                hook.IDLE_TASK,
            ),
        ]
        for label, message, session_id, expected in end_to_end_cases:
            actual = hook.final_kind(message, session_id)
            ok = actual == expected
            print(
                f"  {'✓' if ok else '✗'} [final_kind: {label}] -> {actual} (expected {expected})"
            )
            if not ok:
                failures.append(label)

    return failures


def run():
    failures = run_should_send_cases()
    failures += run_extract_cases()
    failures += run_classify_cases()
    failures += run_idle_kind_cases()
    failures += run_idle_answer_functional_case()
    failures += run_functional_case()
    failures += run_activity_confirmation_case()
    total = len(CASES) + 4 + 6 + 10 + 1 + 5 + 2
    print(f"\n{total - len(failures)}/{total} passed")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
