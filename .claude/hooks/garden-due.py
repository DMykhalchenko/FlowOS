#!/usr/bin/env python3
"""Garden-due — tell a session start when the macro revision is owed (flowos-ops#2883).

The accumulation half of the self-improvement loop speaks while you work; this is the trigger of the
consolidation half. At SessionStart, ONE line, and only when something is due:

  - a living rules file or `MEMORY.md` is over its limit (`size_limits.py`, the table in
    `docs/process/memory-hygiene.md`); or
  - the ops backlog holds `FLOWOS_GARDEN_CATEGORY_LIMIT` (default 5) or more open `self-improve` issues of
    ONE category (`cli-gap`, `instruction-gap`, `tool-bug`) — «5+ findings of one kind».

Silent by default (#3028): below every limit it prints nothing, and it says each reason at most once a day,
so a session that starts three times does not hear it three times. The backlog is read with `gh` under a
timeout and cached (`FLOWOS_GARDEN_CACHE_HOURS`, default 6) so a session start never waits on the network;
`gh` missing, slow or failing means «unknown», and unknown is silent here — the size trigger and the
before-`/clear` nudges still stand. `FLOWOS_GH_BIN` is the test seam. State: `$TMPDIR/flowos-garden-due/`.
Never blocks, fail-open.
"""

import json
import os
import re
import subprocess
import sys
import time
from pathlib import Path

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

try:
    import size_limits  # noqa: E402
except ImportError:  # unknown is silent here: no size trigger, the backlog trigger and the nudges still stand
    size_limits = None

CATEGORIES = ("cli-gap", "instruction-gap", "tool-bug")
REPO = "DMykhalchenko/flowos-ops"
DAY = 24 * 3600


def state_dir():
    d = Path(os.environ.get("TMPDIR", "/tmp")) / "flowos-garden-due"
    d.mkdir(parents=True, exist_ok=True)
    return d


def project_root():
    return Path(os.environ.get("CLAUDE_PROJECT_DIR") or os.getcwd())


def memory_file():
    override = os.environ.get("FLOWOS_MEMORY_DIR")
    if override:
        return Path(override) / "MEMORY.md"
    slug = os.path.abspath(project_root()).replace("/", "-")
    return Path.home() / ".claude" / "projects" / slug / "memory" / "MEMORY.md"


def size_reasons():
    reasons = []
    if size_limits is None:
        return reasons
    memory = memory_file()
    paths = sorted((project_root() / ".claude" / "rules").glob("*.md")) + [memory]
    for path in paths:
        cls = "memory" if path == memory else size_limits.classify(path)
        if cls is None or not path.exists():
            continue
        data = path.read_bytes()
        complaint = size_limits.verdict(
            cls, len(data.decode("utf-8", errors="ignore").splitlines()), len(data)
        )
        if complaint:
            reasons.append(f"{path.name}: {complaint}")
    return reasons


def backlog_counts():
    """{category: open self-improve issues}, from the cache or `gh`; None when it cannot be known."""
    hours = float(os.environ.get("FLOWOS_GARDEN_CACHE_HOURS", 6))
    cache = state_dir() / "backlog.json"
    try:
        data = json.loads(cache.read_text(encoding="utf-8"))
        if time.time() - float(data["at"]) < hours * 3600:
            return data["counts"]
    except (OSError, ValueError, KeyError, TypeError):
        pass
    try:
        out = subprocess.run(
            [
                os.environ.get("FLOWOS_GH_BIN", "gh"),
                "issue",
                "list",
                "--repo",
                REPO,
                "--label",
                "self-improve",
                "--state",
                "open",
                "--limit",
                "100",
                "--json",
                "labels",
            ],
            capture_output=True,
            text=True,
            timeout=6,
        )
        if out.returncode != 0:
            return None
        counts = {c: 0 for c in CATEGORIES}
        for issue in json.loads(out.stdout):
            names = {label.get("name") for label in issue.get("labels", [])}
            for c in CATEGORIES:
                if c in names:
                    counts[c] += 1
    except Exception:
        return None
    try:
        cache.write_text(
            json.dumps({"at": time.time(), "counts": counts}), encoding="utf-8"
        )
    except OSError:
        pass
    return counts


def backlog_reasons():
    counts = backlog_counts()
    if not counts:
        return []
    limit = int(float(os.environ.get("FLOWOS_GARDEN_CATEGORY_LIMIT", 5)))
    return [
        f"{n} open `self-improve` issues of one kind (`{c}`)"
        for c, n in counts.items()
        if n >= limit
    ]


def main():
    try:
        sys.stdin.read()
    except Exception:
        pass
    reasons = size_reasons() + backlog_reasons()
    if not reasons:
        return 0
    marker = state_dir() / "said.json"
    key = "|".join(sorted(re.sub(r"\d+", "N", r) for r in reasons))
    try:
        said = json.loads(marker.read_text(encoding="utf-8"))
        if said.get("key") == key and time.time() - float(said.get("at", 0)) < DAY:
            return 0
    except (OSError, ValueError, TypeError):
        pass
    try:
        marker.write_text(json.dumps({"key": key, "at": time.time()}), encoding="utf-8")
    except OSError:
        pass
    sys.stdout.write(
        json.dumps(
            {
                "hookSpecificOutput": {
                    "hookEventName": "SessionStart",
                    "additionalContext": "🌱 `/garden` is due — "
                    + "; ".join(reasons)
                    + " (docs/process/memory-hygiene.md). Run it when the current task allows.",
                }
            }
        )
    )
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except SystemExit:
        raise
    except BaseException:
        sys.exit(0)
