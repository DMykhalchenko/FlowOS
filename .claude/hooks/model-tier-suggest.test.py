#!/usr/bin/env python3
"""Tests for model-tier-suggest.py (flowos-ops#846).

Run: python3 .claude/hooks/model-tier-suggest.test.py

Covers the pure classify()/render() logic in-process, and drives the script as
a SUBPROCESS for main()'s fail-open path and stdin handling — the fail-open
guard lives under `if __name__ == "__main__"`, and an import-only suite can
never reach it (the #2545 lesson: a test that never exercises the real entry
point stays green even when the entry point is broken).
"""

from __future__ import annotations

import importlib.util
import json
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
MODULE_PATH = HERE / "model-tier-suggest.py"

_spec = importlib.util.spec_from_file_location("model_tier_suggest", MODULE_PATH)
mts = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(mts)

_failures: list[str] = []


def check(name: str, cond: bool, detail: str = "") -> None:
    if cond:
        print(f"  ok  {name}")
    else:
        print(f"FAIL  {name}  {detail}")
        _failures.append(name)


# --- classify: silent by default -------------------------------------------

def test_reasoning_prompt_classified() -> None:
    p = "Should we add a new invariant to this aggregate? Thinking about the domain boundary."
    check("reasoning prompt -> reasoning", mts.classify(p) == "reasoning", mts.classify(p))


def test_mechanical_prompt_classified() -> None:
    p = "poll the CI checks, then merge the PR and push"
    check("mechanical prompt -> mechanical", mts.classify(p) == "mechanical", mts.classify(p))


def test_single_incidental_word_silent() -> None:
    p = "fix the format of this ADR paragraph, it reads awkwardly"
    check("single mechanical word (format) alone -> silent", mts.classify(p) is None, mts.classify(p))


def test_mixed_signal_silent() -> None:
    p = "run the tests, then think about whether this violates a tenant invariant"
    check("mixed mechanical+reasoning -> silent (ambiguous)", mts.classify(p) is None, mts.classify(p))


def test_generic_prompt_silent() -> None:
    p = "hey, how's it going"
    check("generic chit-chat -> silent", mts.classify(p) is None, mts.classify(p))


def test_ukrainian_mechanical_prompt_classified() -> None:
    p = "запуши це, задеплой і подивись логи"
    check("UK mechanical prompt -> mechanical", mts.classify(p) == "mechanical", mts.classify(p))


def test_russian_reasoning_prompt_classified() -> None:
    p = "почему этот инвариант должен жить в домене, а не в хендлере"
    check("RU reasoning prompt -> reasoning", mts.classify(p) == "reasoning", mts.classify(p))


def test_injected_scaffolding_ignored() -> None:
    p = ("<task-notification>run build monitor status logs deploy</task-notification>"
         " what's the weather like")
    check("harness scaffolding stripped before scoring", mts.classify(p) is None, mts.classify(p))


# --- render: always conditional, never asserts the current model -----------

def test_render_mechanical_is_conditional() -> None:
    r = mts.render("mechanical")
    check("mechanical render mentions Opus conditionally", "if you're on Opus" in r, r)
    check("mechanical render suggests sonnet", "/model sonnet" in r, r)


def test_render_reasoning_is_conditional() -> None:
    r = mts.render("reasoning")
    check("reasoning render mentions Sonnet conditionally", "if you're on Sonnet" in r, r)
    check("reasoning render suggests opus", "/model opus" in r, r)


# --- subprocess: fail-open + real entry point + dedupe ----------------------

def _run(payload: dict, tmpdir: str) -> subprocess.CompletedProcess:
    return subprocess.run(
        [sys.executable, str(MODULE_PATH)],
        input=json.dumps(payload),
        env={"TMPDIR": tmpdir, "PATH": "/usr/bin:/bin"},
        capture_output=True, text=True, timeout=30,
    )


def test_subprocess_silent_on_reasoning_first_time_mechanical_state() -> None:
    with tempfile.TemporaryDirectory() as d:
        r = _run({"prompt": "hey, how's it going", "session_id": "s1"}, d)
        check("subprocess exit 0 on generic prompt", r.returncode == 0, r.stderr)
        check("subprocess silent on generic prompt", r.stdout.strip() == "", repr(r.stdout))


def test_subprocess_emits_on_mechanical_prompt() -> None:
    with tempfile.TemporaryDirectory() as d:
        r = _run({"prompt": "poll CI checks, merge, push, rebase", "session_id": "s2"}, d)
        check("subprocess exit 0 on mechanical prompt", r.returncode == 0, r.stderr)
        check("subprocess suggests sonnet", "/model sonnet" in r.stdout, repr(r.stdout))


def test_subprocess_dedupes_same_direction_same_session() -> None:
    with tempfile.TemporaryDirectory() as d:
        r1 = _run({"prompt": "poll CI checks, merge, push, rebase", "session_id": "s3"}, d)
        r2 = _run({"prompt": "run the build then bump the format lint", "session_id": "s3"}, d)
        check("first mechanical prompt emits", "/model sonnet" in r1.stdout, repr(r1.stdout))
        check("second mechanical prompt in a row is silent (no repeat nag)",
              r2.stdout.strip() == "", repr(r2.stdout))


def test_subprocess_resurfaces_on_direction_change() -> None:
    with tempfile.TemporaryDirectory() as d:
        r1 = _run({"prompt": "poll CI checks, merge, push, rebase", "session_id": "s4"}, d)
        r2 = _run({"prompt": "should we add a new invariant to this aggregate design",
                    "session_id": "s4"}, d)
        check("mechanical prompt emits", "/model sonnet" in r1.stdout, repr(r1.stdout))
        check("switch to reasoning re-emits (direction changed)",
              "/model opus" in r2.stdout, repr(r2.stdout))


def _write_transcript(path: Path, records: list[dict]) -> None:
    with path.open("w", encoding="utf-8") as fh:
        for r in records:
            fh.write(json.dumps(r) + "\n")


def _asst(ts: str, model: str) -> dict:
    return {"timestamp": ts, "message": {"role": "assistant", "model": model}}


def _report(state_dir: str, projects_dir: str, session_id: str | None = None):
    argv = [sys.executable, str(MODULE_PATH), "--report"]
    if session_id:
        argv.append(session_id)
    return subprocess.run(
        argv,
        env={"TMPDIR": state_dir, "CLAUDE_PROJECTS_DIR": projects_dir, "PATH": "/usr/bin:/bin"},
        capture_output=True, text=True, timeout=30,
    )


def test_subprocess_report_nothing_emitted() -> None:
    with tempfile.TemporaryDirectory() as d, tempfile.TemporaryDirectory() as p:
        r = _report(d, p)
        check("report exit 0 on empty state", r.returncode == 0, r.stderr)
        check("report says nothing emitted", "nothing emitted" in r.stdout, repr(r.stdout))


def test_subprocess_report_adopted_suggestion() -> None:
    with tempfile.TemporaryDirectory() as d, tempfile.TemporaryDirectory() as p:
        sid = "sess-adopted"
        r1 = _run({"prompt": "poll CI checks, merge, push, rebase",
                   "session_id": sid, "timestamp": "2026-07-28T20:00:00Z"}, d)
        check("mechanical suggestion emitted", "/model sonnet" in r1.stdout, repr(r1.stdout))
        _write_transcript(Path(p) / f"{sid}.jsonl",
                           [_asst("2026-07-28T20:01:00Z", "claude-sonnet-5")])
        r2 = _report(d, p, sid)
        check("report exit 0", r2.returncode == 0, r2.stderr)
        check("report shows adopted 1/1", "1/1" in r2.stdout, repr(r2.stdout))


def test_subprocess_report_ignored_suggestion() -> None:
    with tempfile.TemporaryDirectory() as d, tempfile.TemporaryDirectory() as p:
        sid = "sess-ignored"
        r1 = _run({"prompt": "poll CI checks, merge, push, rebase",
                   "session_id": sid, "timestamp": "2026-07-28T20:00:00Z"}, d)
        check("mechanical suggestion emitted", "/model sonnet" in r1.stdout, repr(r1.stdout))
        _write_transcript(Path(p) / f"{sid}.jsonl",
                           [_asst("2026-07-28T20:01:00Z", "claude-opus-4-8")])
        r2 = _report(d, p, sid)
        check("report exit 0", r2.returncode == 0, r2.stderr)
        check("report shows adopted 0/1 (stayed on opus)", "0/1" in r2.stdout, repr(r2.stdout))


def test_subprocess_report_unknown_transcript() -> None:
    with tempfile.TemporaryDirectory() as d, tempfile.TemporaryDirectory() as p:
        sid = "sess-no-transcript"
        r1 = _run({"prompt": "poll CI checks, merge, push, rebase",
                   "session_id": sid, "timestamp": "2026-07-28T20:00:00Z"}, d)
        check("mechanical suggestion emitted", "/model sonnet" in r1.stdout, repr(r1.stdout))
        r2 = _report(d, p, sid)  # no transcript written into p
        check("report exit 0", r2.returncode == 0, r2.stderr)
        check("report says no locally readable transcript",
              "no locally readable transcript" in r2.stdout, repr(r2.stdout))


def test_subprocess_malformed_stdin_fails_open() -> None:
    with tempfile.TemporaryDirectory() as d:
        r = subprocess.run(
            [sys.executable, str(MODULE_PATH)],
            input="not json at all {{{",
            env={"TMPDIR": d, "PATH": "/usr/bin:/bin"},
            capture_output=True, text=True, timeout=30,
        )
        check("malformed stdin -> exit 0", r.returncode == 0, r.stderr)
        check("malformed stdin -> silent", r.stdout.strip() == "", repr(r.stdout))


def test_subprocess_empty_prompt_silent() -> None:
    with tempfile.TemporaryDirectory() as d:
        r = _run({"prompt": "   ", "session_id": "s5"}, d)
        check("empty prompt -> exit 0", r.returncode == 0, r.stderr)
        check("empty prompt -> silent", r.stdout.strip() == "", repr(r.stdout))


def test_task_boundary_trigger() -> None:
    """flowos-ops#916 — the tier question only matters at a task boundary, and bound to
    UserPromptSubmit this hook fired a handful of times per shift while the work happened between
    those prompts. It now also fires on issue start/get/finish and pr merge."""
    with tempfile.TemporaryDirectory() as d:
        r = _run({"session_id": "b1",
                  "tool_input": {"command": "flowos issue start 3391"},
                  "tool_response": {"stdout": "Title: rebase the branch, merge the PR, deploy and poll CI"}}, d)
        check("a task boundary classifies and speaks", r.stdout.strip() != "", repr(r.stdout))

        # #2545: a PostToolUse hook's plain stdout reaches the user and is dropped before the agent
        # sees it — assert the CHANNEL, or this rehang swaps one silence for another while the suite
        # stays green.
        try:
            delivered = json.loads(r.stdout)["hookSpecificOutput"]["additionalContext"]
        except Exception:
            delivered = ""
        check("delivered via hookSpecificOutput.additionalContext", bool(delivered), repr(r.stdout))

    with tempfile.TemporaryDirectory() as d:
        r = _run({"session_id": "b2", "tool_input": {"command": "ls -la"},
                  "tool_response": {"stdout": "x"}}, d)
        check("an unrelated Bash command stays silent", r.stdout.strip() == "", repr(r.stdout))

    # Found live on the sibling hook: matching the phrase anywhere in the command line made a heredoc
    # whose BODY contained it trigger the hook. Same pattern here, same guard.
    with tempfile.TemporaryDirectory() as d:
        r = _run({"session_id": "b3",
                  "tool_input": {"command": 'python3 - <<PY\nx = "flowos pr merge 931"\nPY'},
                  "tool_response": {"stdout": "done"}}, d)
        check("the phrase inside a heredoc is not a boundary", r.stdout.strip() == "", repr(r.stdout))


def main() -> int:
    for fn in sorted(k for k in globals() if k.startswith("test_")):
        print(f"\n{fn}")
        globals()[fn]()
    print()
    if _failures:
        print(f"{len(_failures)} FAILED: {', '.join(_failures)}")
        return 1
    print("all passed")
    return 0


if __name__ == "__main__":
    sys.exit(main())
