#!/usr/bin/env python3
"""Tests for usage-budget.py (flowos-ops#827).

Run: python3 .claude/hooks/usage-budget.test.py

Covers the pure pricing/dedup/window logic in-process, and drives the script as
a SUBPROCESS for the fail-open path — the `main()` fail-open guard lives under
`if __name__ == "__main__"`, and an import-only suite can never reach it (the
#2545 lesson: a test that never exercises the real entry point stays green even
when the entry point is broken).
"""

from __future__ import annotations

import importlib.util
import json
import subprocess
import sys
import tempfile
from datetime import datetime, timedelta, timezone
from pathlib import Path

HERE = Path(__file__).resolve().parent
MODULE_PATH = HERE / "usage-budget.py"

_spec = importlib.util.spec_from_file_location("usage_budget", MODULE_PATH)
ub = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(ub)

_failures: list[str] = []


def check(name: str, cond: bool, detail: str = "") -> None:
    if cond:
        print(f"  ok  {name}")
    else:
        print(f"FAIL  {name}  {detail}")
        _failures.append(name)


def approx(a: float, b: float, tol: float = 1e-6) -> bool:
    return abs(a - b) <= tol


# --- pricing / tier ---------------------------------------------------------


def test_tier_matching() -> None:
    check("tier opus", ub._tier("claude-opus-4-8") == "opus")
    check("tier sonnet", ub._tier("claude-sonnet-5") == "sonnet")
    check("tier haiku", ub._tier("claude-haiku-4-5") == "haiku")
    check("tier unknown->opus", ub._tier("claude-mystery-9") == "opus")
    check("tier empty->opus", ub._tier("") == "opus")


def test_cost_components() -> None:
    # 1M input tokens on opus == $5.00
    check("opus input", approx(ub._cost("opus", {"input_tokens": 1_000_000}), 5.00))
    # 1M output on opus == $25.00
    check("opus output", approx(ub._cost("opus", {"output_tokens": 1_000_000}), 25.00))
    # cache read = 0.1x input -> $0.50/M on opus
    check(
        "opus cache_read",
        approx(ub._cost("opus", {"cache_read_input_tokens": 1_000_000}), 0.50),
    )
    # flat cache_creation (no split) prices at 5m = 1.25x = $6.25/M
    check(
        "opus cache_create flat",
        approx(ub._cost("opus", {"cache_creation_input_tokens": 1_000_000}), 6.25),
    )
    # split: 1h at 2x ($10), 5m at 1.25x ($6.25) on opus
    split = {
        "cache_creation": {
            "ephemeral_1h_input_tokens": 1_000_000,
            "ephemeral_5m_input_tokens": 1_000_000,
        }
    }
    check("opus cache_create split", approx(ub._cost("opus", split), 10.00 + 6.25))
    # split takes precedence over the flat field when both present
    both = {
        "cache_creation_input_tokens": 1_000_000,
        "cache_creation": {"ephemeral_5m_input_tokens": 1_000_000},
    }
    check("split beats flat", approx(ub._cost("opus", both), 6.25))
    # non-int usage values ignored, not crash
    check(
        "bad usage vals",
        ub._cost("opus", {"input_tokens": None, "output_tokens": "x"}) == 0.0,
    )


# --- compute: window, dedup, mtime -----------------------------------------


def _write_jsonl(path: Path, records: list[dict]) -> None:
    with path.open("w", encoding="utf-8") as fh:
        for r in records:
            fh.write(json.dumps(r) + "\n")


def _rec(ts: datetime, mid: str, req: str, model: str, usage: dict) -> dict:
    return {
        "timestamp": ts.isoformat().replace("+00:00", "Z"),
        "requestId": req,
        "message": {"id": mid, "role": "assistant", "model": model, "usage": usage},
    }


def test_compute_window_and_dedup() -> None:
    now = datetime(2026, 7, 27, 12, 0, 0, tzinfo=timezone.utc)
    with tempfile.TemporaryDirectory() as d:
        proj = Path(d)
        opus_1m_out = {"output_tokens": 1_000_000}  # $25 each
        recs = [
            _rec(
                now - timedelta(hours=1), "m1", "r1", "claude-opus-4-8", opus_1m_out
            ),  # today
            _rec(
                now - timedelta(hours=1), "m1", "r1", "claude-opus-4-8", opus_1m_out
            ),  # dup -> ignored
            _rec(
                now - timedelta(days=3), "m2", "r2", "claude-opus-4-8", opus_1m_out
            ),  # in 7d, not today
            _rec(
                now - timedelta(days=30), "m3", "r3", "claude-opus-4-8", opus_1m_out
            ),  # outside 7d
        ]
        _write_jsonl(proj / "s.jsonl", recs)
        res = ub.compute(proj, now, time_budget=5.0)
        check("compute returns tuple", res is not None)
        today, seven = res
        check("today = 1x $25 (dup dropped)", approx(today, 25.0), f"got {today}")
        check("7d = 2x $25 (30d-old excluded)", approx(seven, 50.0), f"got {seven}")


def test_compute_empty_dir_returns_none() -> None:
    with tempfile.TemporaryDirectory() as d:
        check(
            "empty dir -> None",
            ub.compute(Path(d), datetime.now(timezone.utc), 5.0) is None,
        )


def test_compute_missing_dir_returns_none() -> None:
    check(
        "missing dir -> None",
        ub.compute(Path("/no/such/dir/xyz"), datetime.now(timezone.utc), 5.0) is None,
    )


# --- line formatting / threshold -------------------------------------------


def test_line_threshold() -> None:
    quiet = ub.line(10.0, 100.0, warn_today=150, warn_7d=700)
    check("below threshold -> bullet", quiet.strip().startswith("•"), quiet)
    check("below threshold -> no nudge", "consider /clear" not in quiet)

    hot_day = ub.line(200.0, 100.0, warn_today=150, warn_7d=700)
    check("over daily -> warn", hot_day.strip().startswith("⚠"), hot_day)
    check("over daily -> nudge", "consider /clear" in hot_day)

    hot_week = ub.line(10.0, 900.0, warn_today=150, warn_7d=700)
    check("over 7d -> warn", hot_week.strip().startswith("⚠"), hot_week)


def test_fmt() -> None:
    check("fmt small 2dp", ub._fmt(7.32) == "$7.32")
    check("fmt large 0dp", ub._fmt(1296.4) == "$1,296")


# --- subprocess: fail-open + real entry point ------------------------------


def test_subprocess_missing_dir_silent_exit0() -> None:
    r = subprocess.run(
        [sys.executable, str(MODULE_PATH)],
        env={"FLOWOS_USAGE_PROJECTS_DIR": "/no/such/dir/zzz", "PATH": "/usr/bin:/bin"},
        capture_output=True,
        text=True,
        timeout=30,
    )
    check("subprocess exit 0 on missing dir", r.returncode == 0, r.stderr)
    check("subprocess silent on missing dir", r.stdout.strip() == "", repr(r.stdout))


def test_subprocess_emits_line() -> None:
    with tempfile.TemporaryDirectory() as d:
        proj = Path(d)
        now = datetime.now(timezone.utc)
        _write_jsonl(
            proj / "s.jsonl",
            [_rec(now, "m1", "r1", "claude-opus-4-8", {"output_tokens": 1_000_000})],
        )
        r = subprocess.run(
            [sys.executable, str(MODULE_PATH)],
            env={"FLOWOS_USAGE_PROJECTS_DIR": str(proj), "PATH": "/usr/bin:/bin"},
            capture_output=True,
            text=True,
            timeout=30,
        )
        check("subprocess exit 0", r.returncode == 0, r.stderr)
        check("subprocess emits usage line", "usage (est)" in r.stdout, repr(r.stdout))


def main() -> int:
    for fn in sorted(k for k in globals() if k.startswith("test_")):
        print(f"\n{fn}")
        globals()[fn]()
    print()
    if _failures:
        print(f"{len(_failures)} FAILED: {', '.join(_failures)}")
        return 1
    print("all passed")
    return 0


if __name__ == "__main__":
    sys.exit(main())
