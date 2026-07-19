#!/usr/bin/env python3
"""Tests for suite-reach.py — flowos-ops#708 part 3.

Two things are pinned here, and the second matters as much as the first.

WHAT IT SAYS: the #3026 case must be named — a DI registration reaching the ARCHITECTURE suite,
which is where `OrphanedHandlerGuardTests` refused a handler registered with no caller, minutes
after the suite the change's own tests lived in had gone green.

WHAT IT DOES NOT SAY: silence for files this mapping knows nothing about, and one message per suite
SET rather than per file. A hint that fires on everything is scrolled past, and then it cannot help
with the case that matters — the same defect #708 part 2 removed from the DoR warning, and #2328
from the attention pings. A hint that becomes wallpaper is worse than no hint, because it occupies
the slot where a real one would be read.
"""
import json
import subprocess
import sys
from pathlib import Path

HOOK = Path(__file__).with_name("suite-reach.py")


def run(file_path, session="test-session"):
    payload = json.dumps({"tool_input": {"file_path": file_path}, "session_id": session})
    out = subprocess.run(
        [sys.executable, str(HOOK)], input=payload, capture_output=True, text=True, timeout=15
    )
    assert out.returncode == 0, f"hook must never block: exit {out.returncode}"
    if not out.stdout.strip():
        return None
    return json.loads(out.stdout)["hookSpecificOutput"]["additionalContext"]


def test_the_3026_case_is_named():
    msg = run("src/Modules/Integrations/Infrastructure/IntegrationsInfrastructureExtensions.cs", "s1")
    assert msg is not None
    assert "Architecture" in msg
    assert "OrphanedHandlerGuardTests" in msg, "the hint must name the guard that actually fails"


def test_a_razor_edit_names_the_component_suite_and_the_testcontext_trap():
    msg = run("src/Web/Components/Feed/FeedCell.razor", "s2")
    assert msg is not None and "Component" in msg
    assert "FlowOSTestContext" in msg


def test_a_migration_says_ci_will_not_run_it():
    msg = run("src/Modules/Booking/Infrastructure/Migrations/20260101_AddThing.cs", "s3")
    assert msg is not None and "Integration" in msg
    assert "NO container tests" in msg, "the honest part: CI never runs this suite"


def test_a_file_it_knows_nothing_about_says_nothing():
    assert run("README.md", "s4") is None
    assert run("scripts/tooling/activate.ps1", "s5") is None


def test_test_files_are_ignored():
    assert run("tests/Architecture/OrphanedHandlerGuardTests.cs", "s6") is None


def test_the_same_suite_set_is_announced_once_per_session():
    first = run("src/Modules/Booking/Domain/Slot.cs", "s7")
    second = run("src/Modules/Crm/Domain/Client.cs", "s7")
    assert first is not None, "the first edit into a suite is news"
    assert second is None, "the same suite set again is wallpaper"


def test_a_different_suite_set_is_still_announced():
    run("src/Modules/Booking/Domain/Slot.cs", "s8")
    other = run("src/Web/Components/Feed/FeedCell.razor", "s8")
    assert other is not None, "reaching a suite you had not reached is news again"


def test_sessions_are_independent():
    run("src/Modules/Booking/Domain/Slot.cs", "s9")
    assert run("src/Modules/Booking/Domain/Slot.cs", "s10") is not None


def test_malformed_input_fails_open():
    out = subprocess.run(
        [sys.executable, str(HOOK)], input="not json", capture_output=True, text=True, timeout=15
    )
    assert out.returncode == 0
    assert out.stdout.strip() == ""


if __name__ == "__main__":
    failures = 0
    for name, fn in sorted(globals().items()):
        if name.startswith("test_") and callable(fn):
            try:
                fn()
                print(f"  ok   {name}")
            except AssertionError as e:
                failures += 1
                print(f"  FAIL {name}: {e}")
    print(f"\n{'FAILED' if failures else 'all passed'} ({failures} failure(s))")
    sys.exit(1 if failures else 0)
