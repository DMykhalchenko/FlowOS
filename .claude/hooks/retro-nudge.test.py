#!/usr/bin/env python3
"""Tests for retro-nudge.py — driven as a subprocess, one case per branch (#2545)."""

import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path

HOOK = Path(__file__).with_name("retro-nudge.py")


def run():
    failures = []

    def check(name, cond):
        print(f"  {'✓' if cond else '✗'} {name}")
        if not cond:
            failures.append(name)

    with tempfile.TemporaryDirectory() as tmp:

        def hook(mode, payload=None, stdin=None, **env_extra):
            env = {**os.environ, "TMPDIR": tmp, **env_extra}
            return subprocess.run(
                [sys.executable, str(HOOK), mode],
                input=stdin if stdin is not None else json.dumps(payload or {}),
                capture_output=True,
                text=True,
                env=env,
            )

        def bash(session, command, output):
            return hook(
                "--record",
                {
                    "session_id": session,
                    "tool_input": {"command": command},
                    "tool_response": {"stdout": output},
                },
            )

        def edit(session, path):
            return hook(
                "--record", {"session_id": session, "tool_input": {"file_path": path}}
            )

        def stop(session, **extra):
            return hook("--stop", {"session_id": session, **extra})

        # --- Stop: silent unless a retro is due
        check("nothing due → Stop is silent", stop("a").stdout == "")

        # --- due after a task-closing command, asked once
        bash("b", "flowos issue finish 2874", "✓ PR #11010 https://x")
        r = stop("b")
        out = json.loads(r.stdout) if r.stdout else {}
        check(
            "due after `issue finish` → Stop blocks once",
            out.get("decision") == "block",
        )
        check(
            "the block carries the four questions (the fourth: found along the way) and the living file",
            "learned-gotchas.md" in out.get("reason", "")
            and "1." in out["reason"]
            and "3." in out["reason"]
            and "4." in out["reason"]
            and "along the way" in out["reason"],
        )
        check("the second Stop passes", stop("b").stdout == "")

        bash("c", "flowos issue finish 5", "✓ PR #1 u")
        check(
            "stop_hook_active returns at once even when due",
            stop("c", stop_hook_active=True).stdout == "",
        )
        check("…and the retro is still owed afterwards", stop("c").stdout != "")

        bash("d", "flowos issue finish 6", "PR_CREATE_FAILED: no pr")
        check(
            "a failed finish (no PR marker) is not a due retro", stop("d").stdout == ""
        )
        bash("d", "flowos pr merge 7", "refused: not merged")
        check("a refused merge is not a due retro", stop("d").stdout == "")
        bash("d", "flowos pr merge 7", "✓ merged #7")
        check("a successful merge is", stop("d").stdout != "")

        bash("e", "flowos issue finish 8", "✓ PR #8 u")
        stop("e")
        bash("e", "flowos pr merge 8", "✓ merged #8")
        check(
            "once per session: a second closing task does not ask again",
            stop("e").stdout == "",
        )

        # --- context-size trigger
        tr = os.path.join(tmp, "t.jsonl")
        with open(tr, "w", encoding="utf-8") as fh:
            fh.write(
                json.dumps(
                    {
                        "message": {
                            "usage": {
                                "input_tokens": 10,
                                "cache_read_input_tokens": 500000,
                                "cache_creation_input_tokens": 0,
                            }
                        }
                    }
                )
                + "\n"
            )
        check(
            "a big context makes a retro due",
            stop("f", transcript_path=tr).stdout != "",
        )
        small = os.path.join(tmp, "s.jsonl")
        with open(small, "w", encoding="utf-8") as fh:
            fh.write(
                json.dumps(
                    {
                        "message": {
                            "usage": {
                                "input_tokens": 10,
                                "cache_read_input_tokens": 1000,
                            }
                        }
                    }
                )
                + "\n"
            )
        check("…a small one is silent", stop("h", transcript_path=small).stdout == "")
        check(
            "an unreadable transcript is silent, not a guess",
            stop("i", transcript_path="/nonexistent").stdout == "",
        )

        # --- PreCompact
        r = hook("--precompact", {"session_id": "p"})
        pre = json.loads(r.stdout)["hookSpecificOutput"]
        check(
            "PreCompact surfaces the questions as additionalContext",
            pre["hookEventName"] == "PreCompact"
            and "compacted" in pre["additionalContext"],
        )
        check("…once", hook("--precompact", {"session_id": "p"}).stdout == "")
        check("…and never exits non-zero (non-blocking)", r.returncode == 0)
        bash("q", "flowos issue finish 9", "✓ PR #9 u")
        stop("q")
        check(
            "PreCompact is silent when the retro was already asked",
            hook("--precompact", {"session_id": "q"}).stdout == "",
        )

        # --- what was produced
        edit("b", "/r/.claude/rules/hooks.md")
        edit("b", "/r/.claude/rules/learned-gotchas.md")
        bash(
            "b",
            "gh issue create --repo DMykhalchenko/flowos-ops --title t",
            "https://x/1",
        )
        bash(
            "b", "gh issue create --repo DMykhalchenko/FlowOS --title t", "https://x/2"
        )
        st = json.loads(
            (Path(tmp) / "flowos-retro" / "b.json").read_text(encoding="utf-8")
        )
        check(
            "a living-rules edit and a flowos-ops issue count; hooks.md and a FlowOS issue do not",
            st.get("produced") == ["rule", "issue"],
        )
        edit("a", "/r/.claude/rules/learned-gotchas.md")
        check(
            "an edit before the retro was asked is not counted",
            "produced" not in load_state(tmp, "a"),
        )

        # --- SessionEnd + report
        hook("--session-end", {"session_id": "b"})
        bash("z", "flowos issue finish 10", "✓ PR #10 u")
        hook("--session-end", {"session_id": "z"})
        rep = subprocess.run(
            [sys.executable, str(HOOK), "--report"],
            capture_output=True,
            text=True,
            env={**os.environ, "TMPDIR": tmp},
        ).stdout
        check(
            "report counts asked and produced",
            "asked and produced a rule or an issue: 1" in rep,
        )
        check(
            "report names a session that ended due but never asked",
            "ended due but never asked: 1" in rep,
        )

        # --- the questions have one source, and the /retro skill reads it
        q = subprocess.run(
            [sys.executable, str(HOOK), "--questions"], capture_output=True, text=True
        )
        check(
            "--questions prints the retro questions",
            q.returncode == 0
            and "Which error or wrong turn happened more than once" in q.stdout,
        )
        skill = HOOK.parents[1] / "skills" / "retro" / "SKILL.md"
        text = skill.read_text(encoding="utf-8") if skill.exists() else ""
        check(
            "the /retro skill exists, short, and points at --questions",
            text.startswith("---")
            and "name: retro" in text
            and "retro-nudge.py --questions" in text
            and len(text.splitlines()) <= 35,
        )
        check(
            "…and does not copy the questions (no second copy to drift)",
            "Which error or wrong turn" not in text and "Which new pattern" not in text,
        )
        check(
            "…it ends with the hand-off and the request for /clear, and says the agent cannot clear",
            "handoff.py write" in text
            and "cannot clear your own context" in text
            and "Ask the owner for `/clear`" in text,
        )

        # --- fail-open
        check(
            "unparseable payload → fail-open",
            hook("--stop", stdin="not json").returncode == 0,
        )
        check(
            "unknown mode → fail-open",
            hook("--nope", {"session_id": "x"}).returncode == 0,
        )

    print(f"{'FAILED' if failures else 'OK'}: {len(failures)} failure(s)")
    return 1 if failures else 0


def load_state(tmp, session):
    p = Path(tmp) / "flowos-retro" / f"{session}.json"
    return json.loads(p.read_text(encoding="utf-8")) if p.exists() else {}


if __name__ == "__main__":
    sys.exit(run())
