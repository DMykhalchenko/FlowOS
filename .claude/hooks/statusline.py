#!/usr/bin/env python3
"""statusLine — put the /clear decision's inputs where the decision is made.

The harness audit (2026-08-29, #4703's parent finding) measured this repo at 99.1% cache-read over
seven days, 296k average context per Opus turn, ~$2.4k/week. Cost per HOUR is flat; cost per TURN
grows with context. So the question at a task boundary is never "should I clear" in the abstract --
it is "am I at 12% or 78%", and nothing was showing that number. `clear-remind` argues it at task
boundaries; this is the always-visible half.

Everything rendered comes from the JSON Claude Code puts on stdin (`context_window` and `cost` are
both in it), so there is no log parsing and no extra subprocess. That matters: the status line runs
on a 300ms debounce and an in-flight script is cancelled when the next update arrives.
`usage-budget.py` deliberately stays out of here -- it walks every session log under a wall-clock
budget, which is right once at session start and wrong sixty times a minute.

`jq` is NOT present on every agent host (measured absent on zenbook, 2026-08-29). The first draft of
this used it and rendered a permanently blank line -- indistinguishable from no status line being
configured at all, which is the `canon-remind` failure of #2545 in a new costume. python3 is what
the rest of the hook suite already depends on.

Fail-open: any malformed or missing input prints nothing and exits 0.
"""

import json
import os
import re
import subprocess
import sys
from pathlib import Path

RESET = "\033[0m"
DIM = "\033[2m"


# Colour by what the number means for the next turn, not by aesthetics.
#   < 40   a fresh session; clearing buys nothing
#   40-69  normal working range
#   70-84  each turn is now materially more expensive than it was
#   85+    compaction territory; finish the thought and clear
def _colour(pct: int) -> str:
    if pct >= 85:
        return "\033[31m"
    if pct >= 70:
        return "\033[33m"
    if pct >= 40:
        return "\033[36m"
    return "\033[32m"


def _bar(pct: int, cells: int = 10) -> str:
    filled = max(0, min(cells, pct * cells // 100))
    return "█" * filled + "·" * (cells - filled)


def _branch() -> str:
    # `git branch --show-current` is a single ref read. Deliberately not `git status`, which scans
    # the index and is the usual reason a status line lags in a large repo.
    try:
        out = subprocess.run(
            ["git", "branch", "--show-current"],
            capture_output=True,
            text=True,
            timeout=1.0,
        )
    except Exception:
        return ""
    return out.stdout.strip() if out.returncode == 0 else ""


def render(payload: dict) -> str:
    model = str((payload.get("model") or {}).get("display_name") or "?")

    cw = payload.get("context_window") or {}
    try:
        pct = int(float(cw.get("used_percentage") or 0))
    except (TypeError, ValueError):
        pct = 0
    pct = max(0, min(100, pct))

    try:
        cost = float((payload.get("cost") or {}).get("total_cost_usd") or 0)
    except (TypeError, ValueError):
        cost = 0.0

    col = _colour(pct)
    parts = [
        f"{DIM}{model}{RESET}",
        f"{col}{_bar(pct)} {pct}%{RESET}",
        f"{DIM}${cost:.2f}{RESET}",
    ]

    branch = _branch()
    if branch:
        parts.append(f"{DIM}{branch}{RESET}")

    # Not decoration: past 200k the session is in a different pricing and compaction regime, and
    # the percentage alone does not say so.
    if payload.get("exceeds_200k_tokens"):
        parts.append(f"{col}>200k{RESET}")

    return "  ".join(parts)


def record_context(payload: dict) -> None:
    """Leave the context percentage where `handoff.py --nudge` can read it (flowos-ops#2873).

    A PostToolUse hook's payload carries no context size, and this script is the one place that sees it.
    Written only when the number changed, so the 300 ms debounce does not become a disk write per tick.
    """
    session = re.sub(r"[^A-Za-z0-9_.-]", "_", str(payload.get("session_id") or ""))
    if not session:
        return
    try:
        pct = int(
            float((payload.get("context_window") or {}).get("used_percentage") or 0)
        )
        path = (
            Path(os.environ.get("TMPDIR", "/tmp"))
            / "flowos-context"
            / f"{session}.json"
        )
        if (
            path.exists()
            and json.loads(path.read_text(encoding="utf-8")).get("pct") == pct
        ):
            return
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(json.dumps({"pct": pct}), encoding="utf-8")
    except Exception:
        return


def main() -> int:
    try:
        payload = json.load(sys.stdin)
    except Exception:
        return 0
    if not isinstance(payload, dict):
        return 0
    try:
        sys.stdout.write(render(payload))
    except Exception:
        return 0
    record_context(payload)
    return 0


if __name__ == "__main__":
    sys.exit(main())
