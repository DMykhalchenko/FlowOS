#!/usr/bin/env python3
"""Session-start Claude Code usage budget line (flowos-ops#827).

Computes today's and the rolling-7-day equivalent API cost from the local
Claude Code session logs (~/.claude/projects/**/*.jsonl) and prints ONE line so
spend is visible at session start instead of a week later via `ccusage`.

Why this exists: a weekly review found 98% of token spend is cache-read from
long sessions re-reading a large accumulated context every turn — invisible in
the moment, only discovered by running ccusage by hand days later. One session
cost ~$590. This surfaces the number when it can still change behaviour.

Design constraints (from the issue and the context-surface #3028 lesson):
  * No network dependency — do NOT shell out to `npx ccusage`. Parse the JSONL
    ourselves with a small hardcoded pricing map.
  * Fast + bounded — only read files whose mtime is inside the window, and stop
    after a wall-clock budget so a huge ~/.claude never stalls session start.
  * Fail-open — any error prints nothing (never raises, never blocks).
  * Silent-by-default threshold — the ⚠ only fires above a configurable bound;
    a plain informational line otherwise.

This is invoked BY session-bootstrap.sh, not wired as its own hook.
Output is a single line on stdout (SessionStart stdout reaches the agent).

Env overrides:
  FLOWOS_USAGE_WARN_TODAY   daily $ threshold for ⚠ (default 150)
  FLOWOS_USAGE_WARN_7D      7-day $ threshold for ⚠ (default 700)
  FLOWOS_USAGE_TIME_BUDGET  max seconds to spend scanning (default 3.0)
  FLOWOS_USAGE_PROJECTS_DIR override projects dir (default ~/.claude/projects)
"""

from __future__ import annotations

import json
import os
import sys
import time
from datetime import datetime, timedelta, timezone
from pathlib import Path

# Base INPUT price per MILLION tokens (USD), verified against the claude-api
# skill's Current Models table (2026-07). Every other rate is derived from it
# via the prompt-caching multipliers: output is per-model (below); cache-read =
# 0.1x input; cache-write 5m = 1.25x input; cache-write 1h = 2x input. Update
# when Anthropic reprices — see flowos-ops#827.
#   input, output
_PRICING = {
    "opus": (5.00, 25.00),
    "sonnet": (3.00, 15.00),
    "haiku": (1.00, 5.00),
}
_CACHE_READ_MULT = 0.10
_CACHE_WRITE_5M_MULT = 1.25
_CACHE_WRITE_1H_MULT = 2.00
# Unknown model -> price as opus (the most expensive tier) so the number is a
# ceiling, never an under-count that reads as "cheap".
_DEFAULT_TIER = "opus"


def _tier(model: str) -> str:
    m = (model or "").lower()
    for name in _PRICING:
        if name in m:
            return name
    return _DEFAULT_TIER


def _cost(model: str, usage: dict) -> float:
    inp, out = _PRICING[_tier(model)]

    def n(d: dict, key: str) -> int:
        v = d.get(key)
        return v if isinstance(v, int) else 0

    total = (
        n(usage, "input_tokens") * inp
        + n(usage, "output_tokens") * out
        + n(usage, "cache_read_input_tokens") * (inp * _CACHE_READ_MULT)
    )
    # Price cache writes by TTL when the split is present (1h costs 2x input,
    # 5m 1.25x); otherwise fall back to the flat cache_creation_input_tokens
    # at the 5m rate.
    split = usage.get("cache_creation")
    if isinstance(split, dict):
        total += n(split, "ephemeral_5m_input_tokens") * (inp * _CACHE_WRITE_5M_MULT)
        total += n(split, "ephemeral_1h_input_tokens") * (inp * _CACHE_WRITE_1H_MULT)
    else:
        total += n(usage, "cache_creation_input_tokens") * (inp * _CACHE_WRITE_5M_MULT)

    return total / 1_000_000.0


def _parse_ts(rec: dict) -> datetime | None:
    ts = rec.get("timestamp")
    if not isinstance(ts, str):
        return None
    try:
        # Claude Code writes RFC3339 with a trailing Z.
        return datetime.fromisoformat(ts.replace("Z", "+00:00"))
    except ValueError:
        return None


def compute(
    projects_dir: Path, now: datetime, time_budget: float
) -> tuple[float, float] | None:
    """Return (today_usd, seven_day_usd), or None if nothing could be read."""
    if not projects_dir.is_dir():
        return None

    start_today = now.replace(hour=0, minute=0, second=0, microsecond=0)
    start_7d = now - timedelta(days=7)
    # mtime floor: a file untouched for >7d cannot hold an in-window record.
    mtime_floor = start_7d.timestamp()

    today = 0.0
    seven = 0.0
    saw_any = False
    # Claude Code repeats the same assistant message's usage across multiple
    # JSONL lines (and across session files). Dedupe on (message.id, requestId)
    # the way ccusage does, or the total roughly doubles.
    seen: set[tuple] = set()
    deadline = time.monotonic() + time_budget

    for path in projects_dir.rglob("*.jsonl"):
        if time.monotonic() > deadline:
            break
        try:
            if path.stat().st_mtime < mtime_floor:
                continue
        except OSError:
            continue
        try:
            with path.open("r", encoding="utf-8", errors="replace") as fh:
                for line in fh:
                    if not line.strip():
                        continue
                    try:
                        rec = json.loads(line)
                    except (ValueError, TypeError):
                        continue
                    msg = rec.get("message")
                    if not isinstance(msg, dict):
                        continue
                    usage = msg.get("usage")
                    if not isinstance(usage, dict):
                        continue
                    when = _parse_ts(rec)
                    if when is None or when < start_7d:
                        continue
                    mid = msg.get("id")
                    if mid is not None:
                        key = (mid, rec.get("requestId"))
                        if key in seen:
                            continue
                        seen.add(key)
                    c = _cost(msg.get("model", ""), usage)
                    if c <= 0:
                        continue
                    saw_any = True
                    seven += c
                    if when >= start_today:
                        today += c
        except OSError:
            continue
        if time.monotonic() > deadline:
            break

    if not saw_any:
        return None
    return today, seven


def _fmt(usd: float) -> str:
    return f"${usd:,.0f}" if usd >= 10 else f"${usd:,.2f}"


def line(today: float, seven: float, warn_today: float, warn_7d: float) -> str:
    hot = today >= warn_today or seven >= warn_7d
    mark = "  ⚠" if hot else "  •"
    tail = ""
    if hot:
        tail = " — heavy; consider /clear between tasks & lighter models for mechanical work (flowos-ops#828/#829)"
    return f"{mark} usage (est): today {_fmt(today)} · 7d {_fmt(seven)}{tail}"


def main() -> int:
    try:
        projects_dir = Path(
            os.environ.get("FLOWOS_USAGE_PROJECTS_DIR")
            or (Path.home() / ".claude" / "projects")
        )
        warn_today = float(os.environ.get("FLOWOS_USAGE_WARN_TODAY", "150"))
        warn_7d = float(os.environ.get("FLOWOS_USAGE_WARN_7D", "700"))
        time_budget = float(os.environ.get("FLOWOS_USAGE_TIME_BUDGET", "3.0"))
        result = compute(projects_dir, datetime.now(timezone.utc), time_budget)
        if result is None:
            return 0  # nothing to say — stay silent
        today, seven = result
        print(line(today, seven, warn_today, warn_7d))
    except Exception:
        # Fail-open: a usage line must never block or noise up session start.
        return 0
    return 0


if __name__ == "__main__":
    sys.exit(main())
