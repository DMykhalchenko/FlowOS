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

import json
import os
import re
import sys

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


def classify(command: str, output: str) -> tuple[str, str] | None:
    """Return (verb, dedupe_key) if this is a SUCCESSFUL task boundary, else None."""
    if not isinstance(command, str) or not command:
        return None
    num_m = _NUM_RE.search(command)
    num = num_m.group(1) if num_m else "?"
    if _FINISH_RE.search(command) and _FINISH_OK.search(output):
        return "issue finish", f"finish:{num}"
    if _MERGE_RE.search(command) and _MERGE_OK.search(output) and not _MERGE_BAD.search(output):
        return "pr merge", f"merge:{num}"
    return None


_MESSAGE = (
    "🧹 Task boundary — `{verb}` succeeded. Consider **/clear** before the next issue. "
    "A fresh session re-reads a small context; a long-running one re-reads its whole "
    "accumulated context on every tool call — that cache-read is ~98% of token spend "
    "(the session-bootstrap usage line shows the running total). /clear is yours to run — "
    "not automatic — so it only happens if you do it here."
)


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
        state = os.path.join(os.environ.get("TMPDIR", "/tmp"), f"flowos-clear-remind-{session}.seen")
        try:
            seen = set(open(state, encoding="utf-8").read().split("\n")) if os.path.exists(state) else set()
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
            {"hookSpecificOutput": {"hookEventName": "PostToolUse",
                                    "additionalContext": _MESSAGE.format(verb=verb)}},
            sys.stdout,
        )
        sys.stdout.write("\n")
    except Exception:
        return 0
    return 0


if __name__ == "__main__":
    sys.exit(main())
