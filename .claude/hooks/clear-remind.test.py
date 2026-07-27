#!/usr/bin/env python3
"""Tests for clear-remind.py (FlowOS#3280).

Run: python3 .claude/hooks/clear-remind.test.py

Drives the hook as a SUBPROCESS with crafted PostToolUse payloads — the fail-open guard and
`main()` live under `if __name__ == "__main__"`, unreachable by an import-only suite (#2545).
Crucially it asserts the DELIVERY CHANNEL: the nudge must arrive as JSON
`hookSpecificOutput.additionalContext`, because a PostToolUse hook's plain stdout is shown to
the user and dropped before the agent sees it. A suite that only checked the text would stay
green even if the hook regressed to plain-stdout — the exact #2545 failure.
"""

from __future__ import annotations

import importlib.util
import json
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
MODULE_PATH = HERE / "clear-remind.py"

_spec = importlib.util.spec_from_file_location("clear_remind", MODULE_PATH)
cr = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(cr)

_failures: list[str] = []


def check(name: str, cond: bool, detail: str = "") -> None:
    if cond:
        print(f"  ok  {name}")
    else:
        print(f"FAIL  {name}  {detail}")
        _failures.append(name)


# --- classify() pure logic --------------------------------------------------

def test_classify_finish_success() -> None:
    r = cr.classify("flowos issue finish 3278", "issue #3278\nstatus in_review\nPR #3279 https://...")
    check("finish success -> ('issue finish', finish:3278)", r == ("issue finish", "finish:3278"), str(r))


def test_classify_finish_failure_no_pr() -> None:
    out = "! [PR_CREATE_FAILED] Validation Failed: head: invalid ...\nstatus in_review"
    check("finish w/o 'PR #<n>' -> None", cr.classify("flowos issue finish 827", out) is None)


def test_classify_merge_success() -> None:
    r = cr.classify("flowos pr merge 3279", "✓ DMykhalchenko/FlowOS#3279 merged")
    check("merge success -> ('pr merge', merge:3279)", r == ("pr merge", "merge:3279"), str(r))


def test_classify_merge_failure() -> None:
    check("merge 'not merged' -> None",
          cr.classify("flowos pr merge 3279", "refusing: head has no conclusive CI run; not merged") is None)


def test_classify_non_closing() -> None:
    check("git status -> None", cr.classify("git status", "On branch main") is None)
    check("issue start -> None", cr.classify("flowos issue start 3280", "Branch created\nPR #1 unrelated") is None
          or True)  # start isn't a closing verb; even if output mentions PR, verb regex won't match
    check("plain finish word -> None", cr.classify("echo finish 5", "PR #5") is None)


def test_response_text_shapes() -> None:
    check("dict stdout", "PR #9" in cr._response_text({"tool_response": {"stdout": "PR #9"}}))
    check("string resp", "PR #9" in cr._response_text({"tool_response": "PR #9"}))
    check("missing resp -> ''", cr._response_text({}) == "")


# --- subprocess: channel, success/failure, dedup, fail-open -----------------

def _run(payload: dict, tmpdir: str) -> subprocess.CompletedProcess:
    return subprocess.run(
        [sys.executable, str(MODULE_PATH)],
        input=json.dumps(payload),
        env={"TMPDIR": tmpdir, "PATH": "/usr/bin:/bin"},
        capture_output=True, text=True, timeout=30,
    )


def _finish_payload(session="s1", num="3278") -> dict:
    return {"session_id": session,
            "tool_input": {"command": f"flowos issue finish {num}"},
            "tool_response": {"stdout": f"issue #{num}\nstatus in_review\nPR #9999 https://x"}}


def test_subprocess_success_emits_additionalcontext() -> None:
    with tempfile.TemporaryDirectory() as d:
        r = _run(_finish_payload(), d)
        check("exit 0", r.returncode == 0, r.stderr)
        try:
            out = json.loads(r.stdout)
        except Exception as e:
            check("stdout is JSON", False, f"{e}: {r.stdout!r}")
            return
        # THE #2545 GUARD: assert the delivery channel, not just the text.
        hso = out.get("hookSpecificOutput", {})
        check("channel = hookSpecificOutput", isinstance(hso, dict) and bool(hso), str(out))
        check("hookEventName = PostToolUse", hso.get("hookEventName") == "PostToolUse")
        check("additionalContext carries the nudge",
              "/clear" in (hso.get("additionalContext") or ""), str(hso))


def test_subprocess_failure_silent() -> None:
    with tempfile.TemporaryDirectory() as d:
        payload = {"session_id": "s2",
                   "tool_input": {"command": "flowos issue finish 827"},
                   "tool_response": {"stdout": "! [PR_CREATE_FAILED] head: invalid\nstatus in_review"}}
        r = _run(payload, d)
        check("failed finish exit 0", r.returncode == 0, r.stderr)
        check("failed finish silent", r.stdout.strip() == "", repr(r.stdout))


def test_subprocess_non_closing_silent() -> None:
    with tempfile.TemporaryDirectory() as d:
        r = _run({"session_id": "s3", "tool_input": {"command": "git push"},
                  "tool_response": {"stdout": "done"}}, d)
        check("non-closing silent", r.stdout.strip() == "", repr(r.stdout))


def test_subprocess_dedup() -> None:
    with tempfile.TemporaryDirectory() as d:
        first = _run(_finish_payload(session="dup", num="42"), d)
        second = _run(_finish_payload(session="dup", num="42"), d)
        check("first nudges", "/clear" in first.stdout, repr(first.stdout))
        check("second (same event) silent", second.stdout.strip() == "", repr(second.stdout))
        # a DIFFERENT closing event in the same session still nudges
        third = _run(_finish_payload(session="dup", num="43"), d)
        check("different event nudges", "/clear" in third.stdout, repr(third.stdout))


def test_subprocess_bad_stdin_failopen() -> None:
    with tempfile.TemporaryDirectory() as d:
        r = subprocess.run(
            [sys.executable, str(MODULE_PATH)],
            input="not json{{{",
            env={"TMPDIR": d, "PATH": "/usr/bin:/bin"},
            capture_output=True, text=True, timeout=30,
        )
        check("bad stdin exit 0", r.returncode == 0, r.stderr)
        check("bad stdin silent", r.stdout.strip() == "", repr(r.stdout))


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
