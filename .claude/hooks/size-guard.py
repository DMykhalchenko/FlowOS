#!/usr/bin/env python3
"""Size guard — a memory or rules file that grew past its limit says so, to the agent (flowos-ops#2882).

PostToolUse on Edit|Write. The limits are `size_limits.py`, the table in `docs/process/memory-hygiene.md`.
The message goes out as `additionalContext`: a PostToolUse hook's plain stdout and stderr never reach the
agent (the #2545 lesson), so «a warning on stderr» would have been mute. Silent below the limit, once per
file per session above it (#3028: a warning on every edit trains everyone to skip it), and never blocking.
`--report` counts the warnings. State: `$TMPDIR/flowos-size-guard/`. Fail-open.
"""

import json
import os
import re
import sys
import time
from pathlib import Path

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

try:
    import size_limits  # noqa: E402
except ImportError:  # fail-open: without the limits there is nothing to compare with
    size_limits = None


def state_dir():
    return Path(os.environ.get("TMPDIR", "/tmp")) / "flowos-size-guard"


def _safe(text):
    return re.sub(r"[^A-Za-z0-9_.-]", "_", text)


def log(event, **extra):
    try:
        d = state_dir()
        d.mkdir(parents=True, exist_ok=True)
        with open(d / "events.jsonl", "a", encoding="utf-8") as fh:
            fh.write(
                json.dumps({"at": int(time.time()), "event": event, **extra}) + "\n"
            )
    except OSError:
        pass


def check(payload):
    if size_limits is None:
        return 0
    ti = payload.get("tool_input") or {}
    path = ti.get("file_path") or ti.get("notebook_path") or ""
    cls = size_limits.classify(path)
    if cls is None:
        return 0
    try:
        data = Path(path).read_bytes()
    except OSError:
        return 0
    lines = len(data.decode("utf-8", errors="ignore").splitlines())
    complaint = size_limits.verdict(cls, lines, len(data))
    if complaint is None:
        return 0
    session = _safe(str(payload.get("session_id") or "unknown"))
    marker = state_dir() / f"{session}.warned"
    try:
        warned = (
            set(marker.read_text(encoding="utf-8").splitlines())
            if marker.exists()
            else set()
        )
        if path in warned:
            return 0
        state_dir().mkdir(parents=True, exist_ok=True)
        marker.write_text("\n".join(sorted(warned | {path})), encoding="utf-8")
    except OSError:
        return 0
    log("warned", cls=cls, file=os.path.basename(path), lines=lines, bytes=len(data))
    sys.stdout.write(
        json.dumps(
            {
                "hookSpecificOutput": {
                    "hookEventName": "PostToolUse",
                    "additionalContext": (
                        f"📏 {os.path.basename(path)}: {complaint}. Before this task ends, compress and "
                        "deduplicate it — delete what is stale, merge what is alike, rewrite stories as "
                        "cause → action (docs/process/memory-hygiene.md; `/garden` when it exists)."
                    ),
                }
            }
        )
    )
    return 0


def report():
    path = state_dir() / "events.jsonl"
    if not path.exists():
        print("size-guard: no warnings raised yet.")
        return 0
    rows = [
        json.loads(line)
        for line in path.read_text(encoding="utf-8").splitlines()
        if line.strip()
    ]
    by = {}
    for r in rows:
        by[r["cls"]] = by.get(r["cls"], 0) + 1
    print(f"warnings raised: {len(rows)}  by class: {by}")
    return 0


def main(argv=None):
    argv = argv if argv is not None else sys.argv
    if len(argv) > 1 and argv[1] == "--report":
        return report()
    try:
        payload = json.load(sys.stdin)
    except Exception:
        return 0
    return check(payload) if isinstance(payload, dict) else 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except SystemExit:
        raise
    except BaseException:
        sys.exit(0)
