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

Bilingual keywords (Zenbook review, PR #3358): a large share of this project's
prompts are Ukrainian/Russian, and an English-only keyword list makes the hook
silent-by-construction for them — the same gap context-surface documents for
its own index. The keyword lists below are not exhaustive translations, just
enough common task-shaped words to close the worst of the gap.

Hit-rate signal (Zenbook review, PR #3358 — the same ask as context-surface's
--report): `--report [session-id]` cross-references each emitted suggestion
against that session's own transcript JSONL (~/.claude/projects/**/<id>.jsonl,
which Claude Code already writes and usage-budget.py already parses) and
reports whether the model actually changed to the suggested tier in the
messages that followed. This is a weaker signal than context-surface's
PostToolUse-Read hook (there is no PostToolUse-equivalent for "the user ran
/model"), and a session with no locally-readable transcript reports as
"unknown" rather than "not adopted" — but it answers the same question this
hook exists to be honest about: does anyone act on it.

Fail-open throughout: any parse/IO problem prints nothing and exits 0 — a
tiering nudge must never fail a prompt.
"""
import json
import os
import re
import sys
from pathlib import Path

# Session state lives alongside every other session-scoped hook (context-surface,
# canon-remind, diagram-remind, notify-attention, flowos-heartbeat) — NOT under
# the daemon-owned .tmp/flowos/ tree.
STATE_DIR = os.path.join(os.environ.get("TMPDIR", "/tmp"), "flowos-model-tier-suggest")
REPORT_WINDOW = 20  # how many emissions to keep per session for --report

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
    # RU/UK: run / merge / rebase / deploy / poll / push / format / restart / build / logs / status
    "запусти", "запусти", "змерджи", "замерджи", "змерж", "ребейз", "задеплой",
    "задеплой", "поллінг", "поллинг", "запуш", "запуши", "формат", "форматуй",
    "перезапусти", "перезапусти", "збілди", "збілдити", "сбилди", "логи",
    "статус", "перейменуй", "перейменуй", "переименуй", "встанови", "установи",
]

REASONING_KEYWORDS = [
    "design", "aggregate", "invariant", "canon", "architecture", "boundary",
    "why", "should we", "security", "domain", "tenant", "threat", "tradeoff",
    "trade-off", "review", "decide", "decision", "plan", "rationale",
    "invariants", "bounded context",
    # RU/UK: design / invariant / canon / architecture / boundary / why /
    # security / domain / decision / rationale
    "дизайн", "інваріант", "инвариант", "канон", "архітектура", "архитектура",
    "межа", "межі", "границ", "чому", "почему", "безпека", "безопасность",
    "домен", "рішення", "решение", "обґрунтування", "обгрунтування",
    "обоснование",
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
    return sum(1 for kw in keywords if re.search(r"\b" + re.escape(kw) + r"\b", text, re.UNICODE))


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


# direction -> the model tier the suggestion points at, for --report matching.
_SUGGESTED_TIER = {"mechanical": "sonnet", "reasoning": "opus"}


def _state_path(session_id):
    safe = re.sub(r"[^A-Za-z0-9_-]", "", session_id or "nosession")[:64] or "nosession"
    return os.path.join(STATE_DIR, f"{safe}.json")


def load_state(path):
    try:
        with open(path, encoding="utf-8") as fh:
            s = json.load(fh)
    except Exception:
        s = {}
    if not isinstance(s, dict):
        s = {}
    emissions = s.get("emissions")
    if not isinstance(emissions, list):
        emissions = []
    return {"emissions": [e for e in emissions if isinstance(e, dict) and "direction" in e and "ts" in e]}


def save_state(path, state):
    try:
        os.makedirs(os.path.dirname(path), exist_ok=True)
        tmp = f"{path}.{os.getpid()}.tmp"
        with open(tmp, "w", encoding="utf-8") as fh:
            json.dump(state, fh)
        os.replace(tmp, path)
    except Exception:
        pass  # a tiering nudge must never fail a prompt


def last_direction(state):
    emissions = state["emissions"]
    return emissions[-1]["direction"] if emissions else None


def record_emission(state, direction, ts):
    state["emissions"] = (state["emissions"] + [{"direction": direction, "ts": ts}])[-REPORT_WINDOW:]


# ── --report: did anyone act on the suggestion? ──────────────────────────────

def _find_transcript(session_id):
    root = Path(os.environ.get("CLAUDE_PROJECTS_DIR", os.path.expanduser("~/.claude/projects")))
    try:
        return next(root.rglob(f"{session_id}.jsonl"), None)
    except Exception:
        return None


def _assistant_models(transcript_path):
    """[(timestamp_str, model)] for every assistant message, in file order."""
    out = []
    try:
        with open(transcript_path, encoding="utf-8", errors="replace") as fh:
            for line in fh:
                line = line.strip()
                if not line:
                    continue
                try:
                    rec = json.loads(line)
                except (ValueError, TypeError):
                    continue
                msg = rec.get("message")
                ts = rec.get("timestamp")
                if isinstance(msg, dict) and msg.get("role") == "assistant" and isinstance(ts, str):
                    model = msg.get("model")
                    if isinstance(model, str):
                        out.append((ts, model))
    except Exception:
        return []
    return out


def _adopted(expected_tier, models_after):
    return any(expected_tier in (m or "").lower() for _ts, m in models_after)


def session_report(session_id):
    """(adopted_count, total_count) or None if the transcript isn't locally readable."""
    state = load_state(_state_path(session_id))
    emissions = state["emissions"]
    if not emissions:
        return (0, 0)
    transcript = _find_transcript(session_id)
    if transcript is None:
        return None
    models = _assistant_models(transcript)
    adopted = 0
    for i, e in enumerate(emissions):
        tier = _SUGGESTED_TIER.get(e["direction"])
        if not tier:
            continue
        after = [m for m in models if m[0] > e["ts"]]
        # Only look as far as the next emission, if any — a later /model switch
        # unrelated to this suggestion shouldn't count as adopting it.
        if i + 1 < len(emissions):
            after = [m for m in after if m[0] <= emissions[i + 1]["ts"]]
        if _adopted(tier, after):
            adopted += 1
    return (adopted, len(emissions))


def _all_session_ids():
    try:
        return sorted(
            name[:-5] for name in os.listdir(STATE_DIR) if name.endswith(".json")
        )
    except Exception:
        return []


def format_report(session_id):
    if session_id:
        res = session_report(session_id)
        if res is None:
            return f"model-tier-suggest: session {session_id} has emissions but no locally readable transcript."
        adopted, total = res
        if total == 0:
            return f"model-tier-suggest: nothing emitted (session {session_id})."
        return (f"model-tier-suggest hit rate: {adopted}/{total} suggestions were followed "
                f"by a matching model switch ({adopted * 100 // total}%), session {session_id}.")

    ids = _all_session_ids()
    if not ids:
        return "model-tier-suggest: nothing emitted (no recorded sessions)."
    total_adopted, total_emitted, unknown = 0, 0, 0
    for sid in ids:
        res = session_report(sid)
        if res is None:
            unknown += 1
            continue
        a, t = res
        total_adopted += a
        total_emitted += t
    lines = [f"model-tier-suggest hit rate across {len(ids)} recorded session(s): "
             + (f"{total_adopted}/{total_emitted} suggestions followed by a matching switch "
                f"({total_adopted * 100 // total_emitted}%)" if total_emitted else "nothing emitted")]
    if unknown:
        lines.append(f"  ({unknown} session(s) had emissions but no locally readable transcript)")
    lines.append("Note: bilingual keyword coverage is partial (English + a small RU/UK set) — "
                 "prompts in other languages, or ones that don't use these exact words, "
                 "under-report by construction, same caveat as context-surface's index.")
    return "\n".join(lines)


# flowos-ops#916 — a tier suggestion is only worth anything at a TASK BOUNDARY: the moment the next
# piece of work is chosen. Bound to `UserPromptSubmit` it fired a handful of times per shift (4 real
# prompts against 110 system injections in one seven-hour session), which cannot affect the cost of
# the hours in between. `clear-remind` already proved the working shape by hanging on the closing
# command; this hook hangs on both ends of the same boundary.
#
# `issue start` / `issue get` — the new task's nature is in the issue text, which classifies far
# better than a chat line. `issue finish` / `pr merge` — the previous task just ended, and the next
# tier is about to be chosen.
_BOUNDARY_RE = re.compile(r"\bflowos\s+(?:issue\s+(?:start|get|finish)|pr\s+merge)\b")
_OUTPUT_BUDGET = 4000


def _response_text(payload):
    tr = payload.get("tool_response")
    if isinstance(tr, str):
        return tr
    if isinstance(tr, dict):
        return "\n".join(v for k, v in tr.items()
                         if k in ("stdout", "stderr", "output", "content") and isinstance(v, str))
    return ""


def _first_command(command):
    """The command actually being run, not text that merely appears inside it.

    Found live: this hook fired on a `python3 - <<PY ...` heredoc whose *body* contained the string
    `flowos issue get`, because the pattern was searched against the whole command line. A guard that
    matches embedded text speaks on the wrong turns, and a hook that speaks on the wrong turns is the
    block everyone learns to skip — the exact failure this rehang exists to fix.
    """
    head = command.lstrip().split("\n", 1)[0]
    # Strip leading env assignments (FOO=bar cmd) so `FLOWOS_X=1 flowos issue get 3` still matches.
    while re.match(r"^[A-Za-z_][A-Za-z0-9_]*=\S*\s+", head):
        head = head.split(None, 1)[1] if " " in head else ""
    return head


def _query_of(payload):
    """(text to classify, is_post_tool). Empty means stay silent, which is the default."""
    prompt = str(payload.get("prompt") or "")
    if prompt:
        return prompt, False

    command = str((payload.get("tool_input") or {}).get("command") or "")
    if not _BOUNDARY_RE.match(_first_command(command)):
        return "", True
    return command + "\n" + _response_text(payload)[:_OUTPUT_BUDGET], True


def _emit(text, post_tool):
    # #2545: a PostToolUse hook's plain stdout goes to the user and is dropped before the agent sees
    # it. Moving the trigger without this branch would have swapped one silence for another.
    if post_tool:
        json.dump({"hookSpecificOutput": {"hookEventName": "PostToolUse",
                                          "additionalContext": text}}, sys.stdout)
        sys.stdout.write("\n")
    else:
        sys.stdout.write(text + "\n")


def main(argv):
    if len(argv) > 1 and argv[1] == "--report":
        session_id = argv[2] if len(argv) > 2 else None
        sys.stdout.write(format_report(session_id) + "\n")
        return 0

    try:
        payload = json.load(sys.stdin)
        session_id = str(payload.get("session_id") or "")
        ts = str(payload.get("timestamp") or "")
    except Exception:
        return 0

    prompt, post_tool = _query_of(payload)
    if not prompt.strip():
        return 0

    direction = classify(prompt)
    if direction is None:
        return 0

    state_file = _state_path(session_id)
    state = load_state(state_file)
    if last_direction(state) == direction:
        return 0  # same tier as last time we spoke — don't nag

    record_emission(state, direction, ts)
    save_state(state_file, state)
    _emit(render(direction), post_tool)
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main(sys.argv))
    except SystemExit:
        raise
    except BaseException:
        sys.exit(0)
