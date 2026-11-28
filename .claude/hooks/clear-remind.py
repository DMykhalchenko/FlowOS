#!/usr/bin/env python3
"""PostToolUse(Bash) hook — after a task-closing command succeeds, nudge /clear (FlowOS#3280).

A weekly usage review found 98% of token spend is cache-read from long sessions re-reading a
large accumulated context on every turn (one session ~$590). The single biggest lever is
`/clear` discipline BETWEEN tasks — a fresh session re-reads a small context, a multi-hour one
re-reads a huge one on every tool call. Auto-clearing is deliberately out of scope: it is
destructive and would drop needed mid-task context. This hook can only NUDGE.

It fires only on a SUCCESSFUL task boundary — `flowos issue finish` (task -> in_review + PR)
or `flowos pr merge` (merged) — detected from the command plus a positive success marker in
the tool output (so a failed finish, e.g. a PR-create validation error, does NOT nudge).

Delivery is JSON `hookSpecificOutput.additionalContext`, NOT plain stdout: a PostToolUse
hook's stdout is shown to the user and dropped before the agent sees it (#2545, proved live).
Deduped per session per closing event, fail-open (a nudge must never block a tool result).
"""

import collections
import importlib.util
import json
import os
import re
import sys
import time
from pathlib import Path

# Task-closing verbs and the positive success marker each prints. Requiring a positive marker
# (not merely "no error") is what "only on success" means and keeps the nudge honest: a cross-
# repo `issue finish` that fails PR creation prints `PR_CREATE_FAILED` and NO `PR #<n>`, so it
# correctly does not fire.
_FINISH_RE = re.compile(r"flowos\s+issue\s+finish\b")
_MERGE_RE = re.compile(r"flowos\s+pr\s+merge\b")
_FINISH_OK = re.compile(r"PR\s+#\d+")  # finish success prints "PR #<n> <url>"
_MERGE_OK = re.compile(r"\bmerged\b", re.IGNORECASE)
_MERGE_BAD = re.compile(r"not\s+merged|cannot\s+merge|refus|✗", re.IGNORECASE)
# A trailing issue/PR number lets one session nudge once per DISTINCT closing event.
_NUM_RE = re.compile(r"\b(?:finish|merge)\s+(\d+)")


def _response_text(payload: dict) -> str:
    tr = payload.get("tool_response")
    if isinstance(tr, str):
        return tr
    if isinstance(tr, dict):
        parts = []
        for k in ("stdout", "stderr", "output", "content"):
            v = tr.get(k)
            if isinstance(v, str):
                parts.append(v)
        return "\n".join(parts)
    return ""


_HEREDOC_RE = re.compile(r"<<-?\s*(['\"]?)(\w+)\1[^\n]*\n.*?^\s*\2[ \t]*$", re.S | re.M)
_QUOTED_RE = re.compile(r"\"(?:\\.|[^\"\\])*\"|'[^']*'")


def _executed(command: str) -> str:
    """The command with heredoc bodies and quoted strings removed: words of a merge command that sit in
    text being written (a memory note, a commit message) are not a merge (flowos-ops#3196)."""
    return _QUOTED_RE.sub("", _HEREDOC_RE.sub("", command))


def classify(command: str, output: str) -> tuple[str, str] | None:
    """Return (verb, dedupe_key) if this is a SUCCESSFUL task boundary, else None."""
    if not isinstance(command, str) or not command:
        return None
    command = _executed(command)
    num_m = _NUM_RE.search(command)
    num = num_m.group(1) if num_m else "?"
    if _FINISH_RE.search(command) and _FINISH_OK.search(output):
        return "issue finish", f"finish:{num}"
    if (
        _MERGE_RE.search(command)
        and _MERGE_OK.search(output)
        and not _MERGE_BAD.search(output)
    ):
        return "pr merge", f"merge:{num}"
    return None


_MESSAGE = (
    "🧹 Task boundary — `{verb}` succeeded. Consider **/clear** before the next issue.{cost} "
    "A fresh session re-reads a small context; a long-running one re-reads its whole "
    "accumulated context on every tool call — that cache-read is ~98% of token spend "
    "(the session-bootstrap usage line shows the running total). /clear is yours to run — "
    "not automatic — so it only happens if you do it here. Before you do: run `/garden` (the revision of "
    "memory and rules, docs/process/memory-hygiene.md) — on a short session just the hand-off "
    "(`python3 .claude/hooks/handoff.py write --next-file <file>` — the note in a file, not in a double-quoted `--next`) and the closed ticket out of MEMORY.md, "
    "what you learned under `## Recent Findings` — then ask the owner for `/clear`."
)

# ── the number the nudge is arguing from (FlowOS#3280 -> flowos-ops#956) ─────────────────────
#
# A generic reminder is the shape that gets skipped — the lesson `context-surface` was rewritten
# around twice. The decision at a task boundary is not "should I clear" in the abstract, it is
# "am I at $0.13 a turn or at $0.75", and the agent has that number without showing it.
#
# Measured on flowos-ops#916: cost per HOUR is flat (~$18-19/h in a 28-hour session and a
# one-hour one alike), while cost per TURN grows with context — $0.14 at 190k cache-read,
# $0.75 at 927k. So the lever is turns-in-a-big-context, which is exactly what /clear resets.
#
# The baseline is this session's OWN first turns, not a constant: a hardcoded "fresh costs
# $0.13" rots the moment pricing or the bootstrap size changes, and a measured comparison
# cannot be wrong about the thing it is comparing.
_SAMPLE = 8  # turns averaged at each end
_READ_BUDGET_S = 1.0  # never delay a task-closing command
_USAGE_HINT = '"usage"'  # cheap prefilter: skip json.loads on lines that cannot matter


def _pricing_module():
    """usage-budget.py holds the one pricing table (flowos-ops#827). Import it rather than
    copying the rates — a second copy drifts silently the next time Anthropic reprices."""
    try:
        path = Path(__file__).resolve().parent / "usage-budget.py"
        spec = importlib.util.spec_from_file_location("flowos_usage_budget", path)
        if spec is None or spec.loader is None:
            return None
        mod = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(mod)
        return mod
    except Exception:
        return None


def _session_log(projects_dir: Path, session_id: str) -> Path | None:
    try:
        for candidate in projects_dir.glob(f"*/{session_id}.jsonl"):
            return candidate
    except Exception:
        return None
    return None


def turn_costs(
    path: Path, pricing, now_fn=time.monotonic, budget_s: float = _READ_BUDGET_S
):
    """(first_n, last_n) per-turn costs, or None if the file could not be read in budget.

    Returning None on a budget miss is deliberate: a partial read gives the HEAD of the session
    and not its tail, and the tail is the number being argued from. Reporting the head as "now"
    would be a figure that is precise, wrong, and unfalsifiable by the reader."""
    head: list[float] = []
    tail: collections.deque = collections.deque(maxlen=_SAMPLE)
    seen: set = set()
    started = now_fn()
    try:
        with open(path, encoding="utf-8", errors="replace") as fh:
            for line in fh:
                if now_fn() - started > budget_s:
                    return None
                if _USAGE_HINT not in line:
                    continue
                try:
                    rec = json.loads(line)
                except Exception:
                    continue
                msg = rec.get("message")
                if not isinstance(msg, dict):
                    continue
                usage = msg.get("usage")
                if not isinstance(usage, dict):
                    continue
                # Claude Code repeats each assistant message's usage across lines; ccusage
                # dedupes on the same pair, and without it the total roughly doubles.
                key = (msg.get("id"), rec.get("requestId"))
                if key in seen:
                    continue
                seen.add(key)
                cost = pricing._cost(msg.get("model", ""), usage)
                if len(head) < _SAMPLE:
                    head.append(cost)
                tail.append(cost)
    except Exception:
        return None
    if not tail:
        return None
    return head, list(tail)


def cost_sentence(sampled) -> str:
    """One clause naming the current per-turn cost, and the session's own opening rate when the
    two are far enough apart to be an argument rather than noise. Empty when unknown — a wrong
    number here is worse than none, and silence leaves the generic nudge intact."""
    if not sampled:
        return ""
    head, tail = sampled
    now = sum(tail) / len(tail)
    if now <= 0:
        return ""
    # Same turns at both ends means a short session: report the rate, claim no trend.
    early = (
        sum(head) / len(head) if len(head) >= _SAMPLE and len(tail) >= _SAMPLE else None
    )
    if early and early > 0 and now >= early * 1.5:
        return f" This session is at ~${now:.2f}/turn, up from ~${early:.2f} in its first turns."
    return f" This session is at ~${now:.2f}/turn."


def session_cost_sentence(session_id: str) -> str:
    """Fail-open end to end: no projects dir, no log, no pricing module, a slow disk or a
    malformed line all mean the nudge goes out without a figure, never that it goes out late."""
    try:
        if not session_id:
            return ""
        pricing = _pricing_module()
        if pricing is None:
            return ""
        projects = Path(
            os.environ.get("FLOWOS_USAGE_PROJECTS_DIR")
            or (Path.home() / ".claude" / "projects")
        )
        log = _session_log(projects, session_id)
        if log is None:
            return ""
        return cost_sentence(turn_costs(log, pricing))
    except Exception:
        return ""


def main() -> int:
    try:
        payload = json.load(sys.stdin)
    except Exception:
        return 0
    try:
        ti = payload.get("tool_input") or {}
        command = ti.get("command") or ""
        result = classify(command, _response_text(payload))
        if result is None:
            return 0
        verb, key = result

        # Dedupe per session + closing event so each distinct finish/merge nudges once.
        session = str(payload.get("session_id") or "s")
        state = os.path.join(
            os.environ.get("TMPDIR", "/tmp"), f"flowos-clear-remind-{session}.seen"
        )
        try:
            seen = (
                set(open(state, encoding="utf-8").read().split("\n"))
                if os.path.exists(state)
                else set()
            )
        except Exception:
            seen = set()
        if key in seen:
            return 0
        try:
            with open(state, "a", encoding="utf-8") as fh:
                fh.write(key + "\n")
        except Exception:
            pass

        json.dump(
            {
                "hookSpecificOutput": {
                    "hookEventName": "PostToolUse",
                    "additionalContext": _MESSAGE.format(
                        verb=verb, cost=session_cost_sentence(session)
                    ),
                }
            },
            sys.stdout,
        )
        sys.stdout.write("\n")
    except Exception:
        return 0
    return 0


if __name__ == "__main__":
    sys.exit(main())
