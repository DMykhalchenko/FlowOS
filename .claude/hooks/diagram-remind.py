#!/usr/bin/env python3
"""PostToolUse(Edit|Write) hook — on the first touch of a module's DOMAIN this session, put that
module's class diagram in view and say what to look for in it.

Why this exists (#2536). The `Diagrams reviewed:` field on every issue and PR asks "did you read
it", and "N/A — no module boundary touched" is a truthful answer that costs nothing — so the gate
degraded into a ritual. Meanwhile the one question the diagram answers better than the code did go
unasked, twice in one session, on the same module:

  ScheduleSlot carried a Discipline; RecurringSchedule did not      → #2507
  ScheduleSlot carried a Hall;       RecurringSchedule did not      → #2530

Both were found by a COMPILER ERROR after the change was already designed. Both are visible in one
glance at Scheduling.mmd: two sibling aggregates, side by side, one missing a field the other has.
A class diagram is bad at telling you what a type does — you read the code faster. It is uniquely
good at showing you where the siblings DIVERGE, because the code shows you one file at a time.

So this hook does not ask you to "review the diagram". It names the specific thing to look for, and
it is deliberately not a gate: it fires after the edit, is deduped per module per session, and never
blocks. Disable by removing the entry from .claude/settings.json.
"""
import json
import os
import re
import sys

MODULE_RE = re.compile(r"src/Modules/([^/]+)/[^/]*\.Domain/")


def module_of(fp):
    """The module whose DOMAIN this file belongs to, or None."""
    fp = fp.replace("\\", "/")
    if not fp.endswith(".cs"):
        return None
    m = MODULE_RE.search(fp)
    return m.group(1) if m else None


def message_for(root, module):
    rel = f".tmp/flowos/diagrams/modules/{module}.mmd"
    exists = os.path.exists(os.path.join(root, rel))
    where = f"read {rel}" if exists else f"generate it: `flowos diagram generate {module}`"

    return (
        f"📐 {module} domain touched — {where}\n"
        f"   Look for ONE thing: where the module's aggregates DIVERGE. The diagram draws them side by "
        f"side, which the code never does — you read one file at a time, so a field that a sibling "
        f"aggregate is missing is invisible until the compiler finds it.\n"
        f"   That is not hypothetical: RecurringSchedule was missing the Discipline (#2507) and then the "
        f"Hall (#2530) that ScheduleSlot carried. Same module, same shape, twice — both caught by a build "
        f"error, after the design was already fixed.\n"
        f"   A diagram whose sources have moved on is worse than none, because it is trusted: "
        f"`flowos diagram check {module}` (--fix to regenerate). And when the PR asks "
        f"'Diagrams reviewed:', answer what it SHOWED about the neighbouring aggregates — 'N/A' is what "
        f"a ritual looks like."
    )


def main():
    try:
        payload = json.load(sys.stdin)
        ti = payload.get("tool_input") or {}
    except Exception:
        return 0

    fp = ti.get("file_path") or ""
    module = module_of(fp)
    if not module:
        return 0

    root = os.environ.get("CLAUDE_PROJECT_DIR", ".")

    # Dedupe per session + module: the point lands once, not on every field you add.
    session = str(payload.get("session_id") or "s")
    state = os.path.join(os.environ.get("TMPDIR", "/tmp"), f"flowos-diagram-remind-{session}.seen")
    try:
        seen = set(open(state, encoding="utf-8").read().split("\n")) if os.path.exists(state) else set()
    except Exception:
        seen = set()
    if module in seen:
        return 0
    try:
        with open(state, "a", encoding="utf-8") as fh:
            fh.write(module + "\n")
    except Exception:
        pass

    sys.stdout.write(message_for(root, module) + "\n")
    return 0


if __name__ == "__main__":
    sys.exit(main())
