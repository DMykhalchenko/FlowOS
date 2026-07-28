#!/usr/bin/env python3
"""UserPromptSubmit hook — suggest a model-tier switch for the incoming prompt
(flowos-ops#846).

Measured 2026-07-28: 97.3% of tokens are cache-read (long sessions re-reading
accumulated context) and 8/8 that day's sessions ran 100% on Opus 4.8, including
purely mechanical work (git, running tests, `flowos issue create`, log reads, CI
polling). The single unpulled lever left is model tiering — but an agent cannot
switch its own model mid-session (`/model` is a user command), so this hook can
only SUGGEST; the user (or a subagent's frontmatter `model:` field) does the
actual switch. See flowos-ops#828/#829 for the sibling usage-optimization work
and usage-budget.py for the running-total line this nudge sits next to.

Design directly reuses the #3028 / #2545 lesson from context-surface.py and
canon-remind: a nudge that fires on every prompt trains the reader to skip it,
which is strictly worse than silence. So:
  * classification requires a HIGH-confidence signal — at least two matched
    mechanical keywords with zero reasoning keywords (or vice versa with at
    least one reasoning keyword and zero mechanical ones). Anything ambiguous
    or low-signal stays silent.
  * even a high-confidence classification is suppressed if it is the same
    direction as the last one emitted THIS session — the point is to flag a
    TIER CHANGE, not to repeat "this looks mechanical" on every one of twenty
    consecutive mechanical prompts.
  * the hook has no reliable way to know the session's current model (the
    UserPromptSubmit payload carries no model field), so the suggestion is
    phrased conditionally ("if you're on Opus, consider …") so it is never
    wrong regardless of which model is actually running.

Fail-open throughout: any parse/IO problem prints nothing and exits 0 — a
tiering nudge must never fail a prompt.
"""
import json
import os
import re
import sys

# Session state lives alongside every other session-scoped hook (context-surface,
# canon-remind, diagram-remind, notify-attention, flowos-heartbeat) — NOT under
# the daemon-owned .tmp/flowos/ tree.
STATE_DIR = os.path.join(os.environ.get("TMPDIR", "/tmp"), "flowos-model-tier-suggest")

# Require >=2 matches with zero opposite-signal matches before speaking at all —
# a single incidental word ("fix the format of this ADR") must not fire.
MIN_MECHANICAL_HITS = 2
MIN_REASONING_HITS = 1

MECHANICAL_KEYWORDS = [
    "run", "rerun", "re-run", "merge", "rebase", "deploy", "poll", "polling",
    "ci", "checks", "file issue", "format", "rename", "bump", "lint",
    "screenshot", "read logs", "read the log", "git", "push", "status",
    "watch", "logs", "restart", "retry", "monitor", "build", "install",
    "grep", "search for", "commit",
]

REASONING_KEYWORDS = [
    "design", "aggregate", "invariant", "canon", "architecture", "boundary",
    "why", "should we", "security", "domain", "tenant", "threat", "tradeoff",
    "trade-off", "review", "decide", "decision", "plan", "rationale",
    "invariants", "bounded context",
]

# Same harness-scaffolding stripper as context-surface.py — a coordination-watch
# notification's own boilerplate ("background", "monitor", "status") must not be
# scored as if a person typed it.
_INJECTED_BLOCK = re.compile(
    r"<(task-notification|system-reminder|local-command-stdout|command-name|command-message|command-args)\b.*?</\1>",
    re.DOTALL | re.IGNORECASE,
)
_INJECTED_MARKER = re.compile(
    r"^\s*\[SYSTEM NOTIFICATION - NOT USER INPUT\].*?(?=\n\s*\n|\Z)",
    re.DOTALL | re.IGNORECASE | re.MULTILINE,
)


def strip_injected(text):
    text = _INJECTED_BLOCK.sub(" ", text)
    text = _INJECTED_MARKER.sub(" ", text)
    return text


def _count_hits(text, keywords):
    return sum(1 for kw in keywords if re.search(r"\b" + re.escape(kw) + r"\b", text))


def classify(prompt):
    """Return 'mechanical', 'reasoning', or None (ambiguous/low-signal -> silent)."""
    text = strip_injected(prompt).lower()
    mech = _count_hits(text, MECHANICAL_KEYWORDS)
    reason = _count_hits(text, REASONING_KEYWORDS)
    if reason >= MIN_REASONING_HITS and mech == 0:
        return "reasoning"
    if mech >= MIN_MECHANICAL_HITS and reason == 0:
        return "mechanical"
    return None


def render(direction):
    if direction == "mechanical":
        return ("⚙️ This looks mechanical (run/merge/rebase/deploy/poll/format/…) "
                "— if you're on Opus, consider `/model sonnet` for this task "
                "(flowos-ops#846).")
    return ("\U0001f9e0 This looks reasoning-heavy (design/architecture/invariant/security/…) "
            "— if you're on Sonnet, consider `/model opus` for this task "
            "(flowos-ops#846).")


def _state_path(session_id):
    safe = re.sub(r"[^A-Za-z0-9_-]", "", session_id or "nosession")[:64] or "nosession"
    return os.path.join(STATE_DIR, f"{safe}.json")


def load_last_direction(path):
    try:
        with open(path, encoding="utf-8") as fh:
            s = json.load(fh)
        d = s.get("last_direction")
        return d if d in ("mechanical", "reasoning") else None
    except Exception:
        return None


def save_last_direction(path, direction):
    try:
        os.makedirs(os.path.dirname(path), exist_ok=True)
        tmp = f"{path}.{os.getpid()}.tmp"
        with open(tmp, "w", encoding="utf-8") as fh:
            json.dump({"last_direction": direction}, fh)
        os.replace(tmp, path)
    except Exception:
        pass  # a tiering nudge must never fail a prompt


def main(argv):
    try:
        payload = json.load(sys.stdin)
        prompt = str(payload.get("prompt") or "")
        session_id = str(payload.get("session_id") or "")
    except Exception:
        return 0
    if not prompt.strip():
        return 0

    direction = classify(prompt)
    if direction is None:
        return 0

    state_file = _state_path(session_id)
    if load_last_direction(state_file) == direction:
        return 0  # same tier as last time we spoke — don't nag

    save_last_direction(state_file, direction)
    sys.stdout.write(render(direction) + "\n")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main(sys.argv))
    except SystemExit:
        raise
    except BaseException:
        sys.exit(0)
