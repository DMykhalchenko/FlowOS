#!/usr/bin/env python3
"""Regression tests for flowos-heartbeat.py. Run: python3 flowos-heartbeat.test.py

(1) should_send() cases assert the throttle decision directly (no state, within window,
at/after the window). (2) a functional case drives main() end to end with a fake spawner
to prove a burst of tool calls inside one throttle window spawns exactly one heartbeat,
and a call after the window spawns a second.
"""

import importlib.util
import io
import json
import os
import pathlib
import sys
import tempfile

_spec = importlib.util.spec_from_file_location(
    "flowos_heartbeat", pathlib.Path(__file__).with_name("flowos-heartbeat.py")
)
hook = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(hook)


def run_should_send_cases():
    failures = []
    with tempfile.TemporaryDirectory() as tmp:
        no_state_path = os.path.join(tmp, "no-state.state")
        cases = [
            ("no prior state — first heartbeat", no_state_path, None, 1000, True),
        ]
        for label, path, prior, now, expected in cases:
            if prior is not None:
                with open(path, "w", encoding="utf-8") as f:
                    f.write(str(prior))
            actual = hook.should_send(path, now)
            ok = actual == expected
            mark = "✓" if ok else "✗"
            print(f"  {mark} [{label}] -> {actual} (expected {expected})")
            if not ok:
                failures.append(label)

        window_cases = [
            (
                "within the window — suppressed",
                1000,
                1000 + hook.HEARTBEAT_INTERVAL_SECONDS - 1,
                False,
            ),
            (
                "exactly at the window — sends",
                1000,
                1000 + hook.HEARTBEAT_INTERVAL_SECONDS,
                True,
            ),
            (
                "well past the window — sends",
                1000,
                1000 + hook.HEARTBEAT_INTERVAL_SECONDS + 500,
                True,
            ),
        ]
        for label, prior, now, expected in window_cases:
            path = os.path.join(tmp, f"{label.replace(' ', '_')}.state")
            with open(path, "w", encoding="utf-8") as f:
                f.write(str(prior))
            actual = hook.should_send(path, now)
            ok = actual == expected
            mark = "✓" if ok else "✗"
            print(f"  {mark} [{label}] -> {actual} (expected {expected})")
            if not ok:
                failures.append(label)

    return failures


def run_functional_case():
    """A burst of tool calls inside one throttle window spawns exactly one heartbeat process;
    a call after the window spawns a second."""
    spawned = []
    hook.spawn_heartbeat = lambda: spawned.append(True)

    fake_now = [1000]
    hook.time.time = lambda: fake_now[0]

    with tempfile.TemporaryDirectory() as tmp:
        os.environ["TMPDIR"] = tmp

        def invoke():
            payload = json.dumps({"session_id": "deadbeef0000"})
            old_stdin = sys.stdin
            sys.stdin = io.StringIO(payload)
            try:
                hook.main()
            finally:
                sys.stdin = old_stdin

        invoke()
        invoke()
        invoke()

        ok = True
        if len(spawned) != 1:
            print(
                f"  ✗ expected exactly 1 spawn for 3 calls inside one window, got {len(spawned)}"
            )
            ok = False
        else:
            print(
                "  ✓ [functional] 3 tool calls inside one throttle window -> 1 heartbeat spawn"
            )

        fake_now[0] += hook.HEARTBEAT_INTERVAL_SECONDS
        invoke()

        if len(spawned) != 2:
            print(
                f"  ✗ expected a 2nd spawn once the window elapsed, got {len(spawned)}"
            )
            ok = False
        else:
            print("  ✓ [functional] a call after the window elapsed -> a 2nd spawn")

        return [] if ok else [("functional", True, False)]


def run_activity_stamp_case():
    """flowos-ops#1605 — the activity stamp must be written on EVERY tool call, NOT throttled.

    notify-attention reads this file to tell a parked session from a working one across two
    notifications ~60s apart. If it inherited the 300s heartbeat throttle, the two would look
    identical for up to five minutes and the idle fix would silently revert to the behaviour
    it replaced — fail-open, so nothing would look broken. That is what this asserts.
    """
    failures = []
    hook.spawn_heartbeat = lambda: None
    fake_now = [1000]
    hook.time.time = lambda: fake_now[0]

    with tempfile.TemporaryDirectory() as tmp:
        os.environ["TMPDIR"] = tmp
        sid = "deadbeef0000"

        def invoke():
            old_stdin = sys.stdin
            sys.stdin = io.StringIO(json.dumps({"session_id": sid}))
            try:
                hook.main()
            finally:
                sys.stdin = old_stdin

        def stamp():
            with open(hook.activity_path(sid), encoding="utf-8") as f:
                return int(f.read().strip())

        invoke()
        first = stamp()

        # A second call well INSIDE the throttle window: the heartbeat spawn is suppressed,
        # the activity stamp must still move.
        fake_now[0] += 5
        invoke()
        second = stamp()

        if first != 1000:
            print(f"  ✗ [activity] first tool call must stamp 1000, got {first}")
            failures.append("activity first")
        elif second != 1005:
            print(
                f"  ✗ [activity] a call inside the throttle window must still stamp (expected 1005, got {second}) — the stamp inherited the heartbeat throttle"
            )
            failures.append("activity throttled")
        else:
            print(
                "  ✓ [activity] every tool call stamps, including inside the heartbeat throttle window"
            )

    return failures


def run():
    failures = run_should_send_cases()
    failures += run_functional_case()
    failures += run_activity_stamp_case()
    total = 4 + 2 + 1
    print(f"\n{total - len(failures)}/{total} passed")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
