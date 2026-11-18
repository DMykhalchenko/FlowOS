#!/usr/bin/env python3
"""PostToolUse(Bash) hook — flag a capped/summarized read that looks like absence (FlowOS#4896).

The instruction-only version of this rule ("do not conclude absence from a capped or silent
search") already existed in FOUR written forms on 2026-09-01 — AGENTS.md → Evidence, a
session-memory entry written the day before, a team-chat rule, and FlowOS#4895's own body — and
was still broken a FIFTH time eleven minutes after the fourth form was written, by the same
author, verifying a peer report of the identical class (`ls -la ~/.flowos/ | head -6` on a
17-entry directory; the file being looked for was ninth). What caught THAT case was not memory —
it was counting. So the remedy here is mechanical, not another phrasing.

Fires only when ALL THREE hold, and the third is what makes it rare:
  1. the command is SET-PRODUCING (grep/rg/ls/find/git log|grep/gh … list/flowos … list|status)
     — a command whose result is a set whose completeness could be claimed. `cat file | head -20`
     never matches: no completeness claim exists there and nothing is at risk.
  2. it carries an explicit cap (`| head [-N]`, `| tail [-N]`, `--limit N`, `sed -n 1,Np`).
  3. AND stdout line count equals the cap exactly. Below the cap nothing was cut and there is
     nothing to say; at the cap, truncation is near-certain.

A second, cap-free trigger covers the Yoda case (#4895 case 5): a runner prints a summary count
that disagrees with what it enumerated on the same screen (xUnit's `Failed: 35` beside 23 printed
`[FAIL]` lines) — nobody capped anything, the runner just doesn't print them all and names the
true total right next to what it does print.

WHAT THIS MUST NOT BECOME. `.claude/rules/hooks.md` is emphatic and has paid for it three times:
silence is the design, a block that appears constantly trains the reader to skip it, which is
strictly worse than absence because everyone believes the aid is there (canon-remind before
#2545; context-surface 282 pointers → 15 in #3028). Condition 3 above is the whole design —
without it this hook should not exist. It also never re-runs the observed command: re-execution
of an arbitrary shell command has side effects, so the hook reports the shape and names the
action instead.

Delivery is JSON `hookSpecificOutput.additionalContext`, not plain stdout — a PostToolUse hook's
stdout is shown to the user and dropped before the agent sees it (#2545, proved live).
Deduped per session per distinct trigger key; fail-open (a nudge must never block a tool result).
"""

import json
import os
import re
import sys

# ── condition 1: set-producing commands ──────────────────────────────────────────────────────
#
# Anchored at the start of the command (past optional leading env assignments) so a command that
# merely CONTAINS one of these words as a substring elsewhere (a file named `findme.txt`) does
# not match. Under-triggering here is the safe failure mode — condition 3 is what keeps this rare
# on the commands that DO match, and a false negative just means silence, same as today.
_SET_PRODUCING = re.compile(
    r"^\s*(?:[A-Za-z_][A-Za-z0-9_]*=\S+\s+)*"
    r"(?:"
    r"git\s+(?:grep|log)\b"
    r"|grep\b|egrep\b|fgrep\b|rg\b"
    r"|ls\b|find\b"
    r"|gh\s+\S+\s+list\b"
    r"|flowos\s+(?:\S+\s+list\b|status\b)"
    r")"
)

# ── condition 2: an explicit cap, and which one applies ──────────────────────────────────────
_HEAD_CAP = re.compile(r"\|\s*head\b(?:\s+(?:-n\s*(\d+)|-(\d+)))?")
_TAIL_CAP = re.compile(r"\|\s*tail\b(?:\s+(?:-n\s*(\d+)|-(\d+)))?")
_LIMIT_CAP = re.compile(r"--limit[=\s](\d+)")
_SEDN_CAP = re.compile(r"sed\s+-n\s+['\"]?1,(\d+)p")

_CHAINED = re.compile(r";|&&|\|\||\n")

_DEFAULT_HEAD_TAIL_N = 10  # GNU head/tail default when no -N/-n N is given


def find_cap(command: str):
    """Return (N, description) for the RIGHTMOST cap in the command, or None.

    Pipeline order is left to right, so the last stage's cap is the one that actually shaped
    stdout. Rightmost-by-position is a cheap proxy for "applied last" and good enough for an
    advisory nudge — this never blocks anything, so an occasional wrong pick costs nothing.
    """
    candidates = []
    for m in _HEAD_CAP.finditer(command):
        n = int(m.group(1) or m.group(2) or _DEFAULT_HEAD_TAIL_N)
        candidates.append((m.start(), n, f"`head` (n={n})"))
    for m in _TAIL_CAP.finditer(command):
        n = int(m.group(1) or m.group(2) or _DEFAULT_HEAD_TAIL_N)
        candidates.append((m.start(), n, f"`tail` (n={n})"))
    for m in _LIMIT_CAP.finditer(command):
        candidates.append((m.start(), int(m.group(1)), f"`--limit {m.group(1)}`"))
    for m in _SEDN_CAP.finditer(command):
        candidates.append((m.start(), int(m.group(1)), f"`sed -n 1,{m.group(1)}p`"))
    if not candidates:
        return None
    candidates.sort(key=lambda c: c[0])
    _, n, desc = candidates[-1]
    return n, desc


# ── the cap-free trigger: a printed summary that disagrees with what was enumerated ──────────
_FAILED_SUMMARY = re.compile(r"\bFailed:\s*(\d+)", re.IGNORECASE)
_FAIL_LINE = re.compile(r"\[FAIL\]")


# The summary check is about a RUNNER that prints a count it computed. Naming the readers of text
# (cat, grep, ...) was a denylist, and it missed `flowos issue get N | sed -n`, whose issue body
# quoted "Failed: 35" and fired the warning (2026-11-18, after #10777). So the check is an allowlist:
# a sub-command must START with a test runner or a flowos/gh verb that prints one. An empty command
# (no context) keeps the old behaviour.
_RUNNER = re.compile(
    r"^\s*(?:[A-Za-z_][A-Za-z0-9_]*=\S+\s+)*(?:timeout\s+\S+\s+)?"
    r"(?:dotnet\s+(?:test|vstest)\b|(?:\./)?dev\.ps1\b|pwsh\b.*\bdev\.ps1\b"
    r"|flowos\s+(?:pipeline\s+(?:status|run|logs?)|pr\s+checks|ci)\b|xunit\b|vstest\.console\b)"
)


def _is_runner(command: str) -> bool:
    return any(_RUNNER.match(part) for part in _CHAINED.split(command))


def check_summary_mismatch(output: str, command: str = ""):
    """Return (summary_n, enumerated_n) when a summary count exceeds what was printed, else None.

    Only fires when the summary is LARGER — that's the truncation-shaped case and the cheapest,
    highest-signal check of the two, because the ground truth is already sitting in the output.
    """
    if command and not _is_runner(command):
        return None
    m = _FAILED_SUMMARY.search(output)
    if not m:
        return None
    summary_n = int(m.group(1))
    enumerated_n = len(_FAIL_LINE.findall(output))
    if summary_n > enumerated_n:
        return summary_n, enumerated_n
    return None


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


_CAP_MSG = (
    "⚠️ This command returned exactly {n} lines — the cap ({cap_desc}). If you are concluding "
    "ABSENCE or COMPLETENESS from this, re-run without the cap or count instead: `grep -c` / "
    "`wc -l` (or the uncapped form of this command)."
)
_SUMMARY_MSG = (
    "⚠️ The output's own summary says `Failed: {summary}` but only {enumerated} `[FAIL]` "
    "line(s) are printed — the runner does not print them all, and names the true count right "
    "beside what it does print. Don't conclude from the enumerated lines alone."
)

# State lives under $TMPDIR, per-session, same convention as clear-remind/model-tier-suggest —
# NOT under the daemon-owned .tmp/flowos/, which a rebuild can wipe.
_STATE_DIR = os.path.join(os.environ.get("TMPDIR", "/tmp"), "flowos-truncation-warn")
_SEEN_CAP = 500  # bound on how many distinct dedupe keys a session's state file keeps


def _state_path(session_id: str) -> str:
    safe = re.sub(r"[^A-Za-z0-9_-]", "", session_id or "nosession")[:64] or "nosession"
    return os.path.join(_STATE_DIR, f"{safe}.json")


def _load_state(path: str) -> dict:
    try:
        with open(path, encoding="utf-8") as fh:
            s = json.load(fh)
        return s if isinstance(s, dict) else {}
    except Exception:
        return {}


def _save_state(path: str, state: dict) -> None:
    try:
        os.makedirs(os.path.dirname(path), exist_ok=True)
        tmp = f"{path}.{os.getpid()}.tmp"
        with open(tmp, "w", encoding="utf-8") as fh:
            json.dump(state, fh)
        os.replace(tmp, path)
    except Exception:
        pass


def handle(payload: dict) -> dict | None:
    """Pure decision: given a PostToolUse(Bash) payload and a mutable state dict, return the
    hookSpecificOutput payload to emit (or None), updating state's counters/dedupe in place."""
    ti = payload.get("tool_input") or {}
    command = ti.get("command") or ""
    output = _response_text(payload)

    state = payload["_state"]
    state["invocations"] = int(state.get("invocations", 0)) + 1

    messages = []

    # A chained command (`a; b | head -30`) pairs b's cap with a's set-producing verb and the
    # combined output's line count means nothing: measured 2026-11-18, `gh label list …; gh pr view … | head -30`.
    if (
        command.strip()
        and _SET_PRODUCING.match(command)
        and not _CHAINED.search(command)
    ):
        cap = find_cap(command)
        if cap is not None:
            n, desc = cap
            state["eligible"] = int(state.get("eligible", 0)) + 1
            if len(output.splitlines()) == n:
                state["cap_fires"] = int(state.get("cap_fires", 0)) + 1
                seen = set(state.get("seen_cap", []))
                key = command.strip()
                if key not in seen:
                    seen.add(key)
                    state["seen_cap"] = list(seen)[-_SEEN_CAP:]
                    messages.append(_CAP_MSG.format(n=n, cap_desc=desc))

    mismatch = check_summary_mismatch(output, command)
    if mismatch is not None:
        summary_n, enumerated_n = mismatch
        state["summary_fires"] = int(state.get("summary_fires", 0)) + 1
        seen = set(state.get("seen_summary", []))
        key = f"{summary_n}:{enumerated_n}"
        if key not in seen:
            seen.add(key)
            state["seen_summary"] = list(seen)[-_SEEN_CAP:]
            messages.append(
                _SUMMARY_MSG.format(summary=summary_n, enumerated=enumerated_n)
            )

    if not messages:
        return None
    return {
        "hookSpecificOutput": {
            "hookEventName": "PostToolUse",
            "additionalContext": "\n\n".join(messages),
        }
    }


# ── --report: does this earn its place, per the hooks-file convention (a number, not a feel) ──


def format_report(session_id: str | None = None) -> str:
    if session_id:
        paths = [_state_path(session_id)]
    else:
        try:
            paths = [
                os.path.join(_STATE_DIR, f)
                for f in os.listdir(_STATE_DIR)
                if f.endswith(".json")
            ]
        except Exception:
            paths = []
    totals = {"invocations": 0, "eligible": 0, "cap_fires": 0, "summary_fires": 0}
    sessions = 0
    for p in paths:
        s = _load_state(p)
        if not s:
            continue
        sessions += 1
        for k in totals:
            totals[k] += int(s.get(k, 0) or 0)
    lines = [f"truncation-warn — {sessions} session(s) with recorded state"]
    lines.append(f"  Bash commands seen:              {totals['invocations']}")
    lines.append(f"  set-producing + capped:          {totals['eligible']}")
    lines.append(f"  cap fired (line count == N):     {totals['cap_fires']}")
    lines.append(f"  summary/enumerated mismatch:     {totals['summary_fires']}")
    if totals["eligible"]:
        rate = totals["cap_fires"] / totals["eligible"] * 100
        lines.append(f"  cap fire rate among eligible commands: {rate:.1f}%")
    return "\n".join(lines)


def main(argv=None) -> int:
    argv = sys.argv if argv is None else argv
    if len(argv) > 1 and argv[1] == "--report":
        session_id = argv[2] if len(argv) > 2 else None
        sys.stdout.write(format_report(session_id) + "\n")
        return 0

    try:
        payload = json.load(sys.stdin)
    except Exception:
        return 0
    try:
        session = str(payload.get("session_id") or "s")
        path = _state_path(session)
        payload["_state"] = _load_state(path)
        result = handle(payload)
        _save_state(path, payload["_state"])
        if result is not None:
            json.dump(result, sys.stdout)
            sys.stdout.write("\n")
    except Exception:
        return 0
    return 0


if __name__ == "__main__":
    sys.exit(main())
