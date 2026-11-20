#!/usr/bin/env python3
"""Retro nudge — a retrospective is asked for once, at a moment that is worth it (flowos-ops#2874).

A hook cannot write memory, and an agent that is asked to reflect at every stop learns to skip it
(#3028). So this asks ONCE per session, only when a retro is due, and says where the answer goes:
a lesson about the repo → `.claude/rules/learned-gotchas.md`; a process or tooling gap → an issue on
flowos-ops; personal or in-flight state → the memory file. Never `CLAUDE.md` / `AGENTS.md`
(`core-guard` refuses that anyway). Modes, one file:

  --record      PostToolUse. Marks a retro DUE after a successful task-closing command (`flowos issue
                finish`, `flowos pr merge` — the same detection `clear-remind` uses) and, once asked,
                counts what the agent produced: an edit of a `.claude/rules/*.md` living file, or a
                `gh issue create` on flowos-ops.
  --stop        Stop. When due and not yet asked (or the context is large): `decision: block` with the
                three questions, ONCE. `stop_hook_active` returns at once — otherwise the agent
                reflects forever. The next Stop passes.
  --precompact  PreCompact. The same questions as `additionalContext`, once, so the agent restates what
                is worth keeping before the loss. Never blocks (compact-skill-guard's contract).
  --session-end SessionEnd. Cannot ask anything; logs whether a retro was due and went unasked.
  --report      How many retros were asked, and how many produced a rule or an issue.
  --questions   Print the retro questions — the single source `/retro` reads.

The hook type is `command`, not `prompt`: the settings schema accepts `type: "prompt"` on Stop,
PreCompact and SessionEnd (CLI 2.1.318), but a prompt hook calls a model on every firing and fails
outside the REPL ("Prompt stop hooks are not yet supported outside REPL" on SessionEnd), so a state-
based decision stays in code. State and event log: `$TMPDIR/flowos-retro/`. Fail-open throughout.
"""

import importlib.util
import json
import os
import re
import sys
import time
from pathlib import Path

DEFAULT_TOKENS = 400_000
NON_LIVING = {"hooks.md", "config-audit.md"}

QUESTIONS = (
    "Retro (once per session): before you stop —\n"
    "1. Which error or wrong turn happened more than once this session?\n"
    "2. Which instruction (AGENTS.md / CLAUDE.md / a skill / a hook message) was missing, wrong or "
    "misleading?\n"
    "3. Which new pattern is worth keeping?\n"
    "4. What did you notice along the way — a bug, tech debt, a flaky test — and is each one in scope here or "
    "filed as an issue?\n"
    "Answer in a few lines, then act on each: a lesson about the repo → `.claude/rules/learned-gotchas.md` "
    "(symptom, cause, the check that proves it, date, who found it); a process or tooling gap → "
    "`gh issue create --repo DMykhalchenko/flowos-ops`; personal or in-flight state → the memory file. "
    "Never edit CLAUDE.md / AGENTS.md. Nothing to record is a valid answer — say so in one line."
)


def state_dir():
    return Path(os.environ.get("TMPDIR", "/tmp")) / "flowos-retro"


def _safe(session):
    return re.sub(r"[^A-Za-z0-9_.-]", "_", session or "unknown")


def load(session):
    try:
        return json.loads(
            (state_dir() / f"{_safe(session)}.json").read_text(encoding="utf-8")
        )
    except (OSError, ValueError):
        return {}


def save(session, st):
    d = state_dir()
    d.mkdir(parents=True, exist_ok=True)
    (d / f"{_safe(session)}.json").write_text(json.dumps(st), encoding="utf-8")


def log(session, event, **extra):
    try:
        d = state_dir()
        d.mkdir(parents=True, exist_ok=True)
        row = {"at": int(time.time()), "session": session, "event": event, **extra}
        with open(d / "events.jsonl", "a", encoding="utf-8") as fh:
            fh.write(json.dumps(row) + "\n")
    except OSError:
        pass


def _clear_remind():
    spec = importlib.util.spec_from_file_location(
        "clear_remind", Path(__file__).with_name("clear-remind.py")
    )
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod


def context_tokens(transcript_path):
    """Tokens in the context at the last assistant turn, or None when it cannot be read."""
    if not transcript_path:
        return None
    try:
        with open(transcript_path, "rb") as fh:
            fh.seek(0, os.SEEK_END)
            size = fh.tell()
            fh.seek(max(0, size - 400_000))
            tail = fh.read().decode("utf-8", errors="ignore")
    except OSError:
        return None
    for line in reversed(tail.splitlines()):
        try:
            usage = (json.loads(line).get("message") or {}).get("usage")
        except ValueError:
            continue
        if isinstance(usage, dict):
            return sum(
                int(usage.get(k) or 0)
                for k in (
                    "input_tokens",
                    "cache_read_input_tokens",
                    "cache_creation_input_tokens",
                )
            )
    return None


def token_threshold():
    try:
        return int(os.environ.get("FLOWOS_RETRO_TOKENS", DEFAULT_TOKENS))
    except ValueError:
        return DEFAULT_TOKENS


def due_reason(st, payload):
    if st.get("due"):
        return st["due"]
    tokens = context_tokens(payload.get("transcript_path"))
    if tokens is not None and tokens >= token_threshold():
        return f"context:{tokens}"
    return None


def record_main(payload):
    session = str(payload.get("session_id") or "")
    ti = payload.get("tool_input") or {}
    st = load(session)
    changed = False
    command = ti.get("command")
    if isinstance(command, str):
        cr = _clear_remind()
        hit = cr.classify(command, cr._response_text(payload))
        if hit and not st.get("due") and not st.get("asked"):
            st["due"] = f"task-closed:{hit[1]}"
            changed = True
            log(session, "due", reason=st["due"])
        if (
            st.get("asked")
            and re.search(r"\bgh\s+issue\s+create\b", command)
            and "flowos-ops" in command
        ):
            st.setdefault("produced", []).append("issue")
            changed = True
            log(session, "produced", kind="issue")
    fp = ti.get("file_path") or ti.get("notebook_path") or ""
    if fp and st.get("asked") and "/.claude/rules/" in fp.replace("\\", "/"):
        if os.path.basename(fp) not in NON_LIVING and fp.endswith(".md"):
            st.setdefault("produced", []).append("rule")
            changed = True
            log(session, "produced", kind="rule")
    if changed:
        save(session, st)
    return 0


def stop_main(payload):
    if payload.get("stop_hook_active"):
        return 0
    session = str(payload.get("session_id") or "")
    st = load(session)
    if st.get("asked"):
        return 0
    reason = due_reason(st, payload)
    if not reason:
        return 0
    st["asked"] = True
    st["asked_reason"] = reason
    save(session, st)
    log(session, "asked", where="stop", reason=reason)
    sys.stdout.write(json.dumps({"decision": "block", "reason": QUESTIONS}))
    return 0


def precompact_main(payload):
    session = str(payload.get("session_id") or "")
    st = load(session)
    if st.get("asked") or st.get("pre_asked"):
        return 0
    st["pre_asked"] = True
    save(session, st)
    log(session, "asked", where="precompact")
    sys.stdout.write(
        json.dumps(
            {
                "hookSpecificOutput": {
                    "hookEventName": "PreCompact",
                    "additionalContext": QUESTIONS.replace(
                        "before you stop", "before this context is compacted"
                    ),
                }
            }
        )
    )
    return 0


def session_end_main(payload):
    if os.environ.get("FLOWOS_RETRO_WORKER"):
        return 0  # the retro-improver's own session is not a session of the owner's (flowos-ops#2876)
    session = str(payload.get("session_id") or "")
    st = load(session)
    log(
        session,
        "session_end",
        due=bool(st.get("due")),
        asked=bool(st.get("asked") or st.get("pre_asked")),
        produced=len(st.get("produced") or []),
    )
    return 0


def report():
    path = state_dir() / "events.jsonl"
    if not path.exists():
        print(
            "retro-nudge: no events logged yet — the hook has not fired in any session."
        )
        return 0
    rows = []
    for line in path.read_text(encoding="utf-8").splitlines():
        try:
            rows.append(json.loads(line))
        except ValueError:
            pass
    sessions = {r["session"] for r in rows}
    asked = {r["session"] for r in rows if r["event"] == "asked"}
    produced = {r["session"] for r in rows if r["event"] == "produced"}
    due = {r["session"] for r in rows if r["event"] == "due"}
    unasked = {
        r["session"]
        for r in rows
        if r["event"] == "session_end" and r.get("due") and not r.get("asked")
    }
    print(
        f"sessions seen: {len(sessions)}  due: {len(due)}  retros asked: {len(asked)}"
    )
    print(f"asked and produced a rule or an issue: {len(asked & produced)}")
    print(f"asked, nothing produced: {len(asked - produced)}")
    print(f"ended due but never asked: {len(unasked)}")
    return 0


def main(argv=None):
    argv = argv if argv is not None else sys.argv
    mode = argv[1] if len(argv) > 1 else ""
    if mode == "--report":
        return report()
    if mode == "--questions":
        # The one source of the retro questions: the Stop hook blocks with them and the `/retro` skill
        # prints them from here, so the two can never drift (flowos-ops#2884).
        print(QUESTIONS)
        return 0
    try:
        payload = json.load(sys.stdin)
    except Exception:
        return 0
    if not isinstance(payload, dict):
        return 0
    return {
        "--record": record_main,
        "--stop": stop_main,
        "--precompact": precompact_main,
        "--session-end": session_end_main,
    }.get(mode, lambda p: 0)(payload)


if __name__ == "__main__":
    try:
        sys.exit(main())
    except SystemExit:
        raise
    except BaseException:
        sys.exit(0)
