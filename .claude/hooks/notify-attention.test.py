#!/usr/bin/env python3
"""Regression tests for notify-attention.py. Run: python3 notify-attention.test.py

Two layers: (1) pure should_send() cases assert the exponential-backoff decision table
directly (60s / 5m / 30m / cap, and immediate-on-state-change), and (2) a functional case
drives main() end to end with a fake send_telegram to prove the DoD's two behaviors:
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


def run_functional_case():
    """repeated identical notifications within a blocked state -> one send;
    a state change -> a new send. Drives main() end to end with a fake sender."""
    sent = []
    heartbeats = []
    hook.send_telegram = lambda text: (sent.append(text), True)[1]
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
        # produced a Telegram send.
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
        hook.send_telegram = lambda text: (sent.append(text), True)[1]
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
    """The closed set. An unrecognised wording must fall into IDLE — failing QUIET — because the
    next wording Claude Code invents would otherwise reopen the exact hole this issue is about."""
    failures = []
    cases = [
        (
            "permission wording",
            "Claude needs your permission to use Bash",
            hook.PERMISSION,
        ),
        ("approval wording", "Waiting for your approval", hook.PERMISSION),
        ("idle wording", "Claude is waiting for your input", hook.IDLE),
        (
            "unknown wording falls back to idle",
            "Something nobody has written yet",
            hook.IDLE,
        ),
        ("empty", "", hook.IDLE),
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
    same = hook.message_key(
        "Claude needs your permission to use Bash"
    ) == hook.message_key("permission required")
    print(
        f"  {'✓' if same else '✗'} [classify: two permission wordings share one dedupe key]"
    )
    if not same:
        failures.append("shared key")
    return failures


def run():
    failures = run_should_send_cases()
    failures += run_extract_cases()
    failures += run_classify_cases()
    failures += run_functional_case()
    failures += run_activity_confirmation_case()
    total = len(CASES) + 4 + 6 + 5 + 2
    print(f"\n{total - len(failures)}/{total} passed")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
