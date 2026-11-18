#!/usr/bin/env python3
"""Tests for truncation-warn.py (FlowOS#4896).

Run: python3 .claude/hooks/truncation-warn.test.py

Drives the hook as a SUBPROCESS with crafted PostToolUse payloads — the fail-open guard and
`main()` live under `if __name__ == "__main__"`, unreachable by an import-only suite (#2545).
Asserts the DELIVERY CHANNEL (JSON `hookSpecificOutput.additionalContext`, not plain stdout,
which a PostToolUse hook's caller drops before the agent ever sees it) and, separately, the
pure `find_cap` / `check_summary_mismatch` logic by import.

The control test (`test_subprocess_below_cap_silent`) is not incidental: without it, nothing
shows this hook discriminates a truncated result from an ordinary one — it would be exactly the
"speaks on every `| head`" anti-pattern the issue explicitly says must not be built.
"""

from __future__ import annotations

import importlib.util
import json
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
MODULE_PATH = HERE / "truncation-warn.py"

_spec = importlib.util.spec_from_file_location("truncation_warn", MODULE_PATH)
tw = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(tw)

_failures: list[str] = []


def check(name: str, cond: bool, detail: str = "") -> None:
    if cond:
        print(f"  ok  {name}")
    else:
        print(f"FAIL  {name}  {detail}")
        _failures.append(name)


# --- find_cap() / _SET_PRODUCING pure logic ----------------------------------


def test_find_cap_bare_head_defaults_to_10() -> None:
    r = tw.find_cap("grep -rn foo . | head")
    check("bare head -> n=10", r is not None and r[0] == 10, str(r))


def test_find_cap_head_dash_n() -> None:
    r = tw.find_cap("ls -la ~/.flowos/ | head -6")
    check("head -6 -> n=6", r is not None and r[0] == 6, str(r))


def test_find_cap_head_dash_n_flag() -> None:
    r = tw.find_cap("git log --oneline | head -n 8")
    check("head -n 8 -> n=8", r is not None and r[0] == 8, str(r))


def test_find_cap_limit_flag() -> None:
    r = tw.find_cap("gh pr list --limit 20")
    check("--limit 20 -> n=20", r is not None and r[0] == 20, str(r))


def test_find_cap_sed_range() -> None:
    r = tw.find_cap("sed -n 1,15p somefile.txt")
    check("sed -n 1,15p -> n=15", r is not None and r[0] == 15, str(r))


def test_find_cap_none_when_uncapped() -> None:
    check("plain grep -> None", tw.find_cap("grep -rn foo .") is None)


def test_find_cap_rightmost_wins() -> None:
    r = tw.find_cap("grep foo . | head -20 | tail -5")
    check("rightmost cap (tail -5) wins", r is not None and r[0] == 5, str(r))


def test_set_producing_matches_the_named_verbs() -> None:
    for cmd in [
        "grep -rn foo .",
        "rg foo .",
        "ls -la",
        "find . -name '*.py'",
        "git log --oneline",
        "git grep foo",
        "gh pr list --limit 20",
        "flowos issue list",
        "flowos status",
    ]:
        check(f"set-producing: {cmd!r}", bool(tw._SET_PRODUCING.match(cmd)))


def test_set_producing_excludes_cat() -> None:
    # The issue's own example of what must NOT fire: no completeness claim is at risk.
    check(
        "cat is not set-producing",
        not tw._SET_PRODUCING.match("cat file.txt | head -20"),
    )


# --- check_summary_mismatch() -------------------------------------------------


def test_summary_mismatch_detected() -> None:
    output = "[FAIL] a\n[FAIL] b\n[FAIL] c\nFailed: 35, Passed: 20"
    r = tw.check_summary_mismatch(output)
    check("23-vs-35 style mismatch -> (35, 3)", r == (35, 3), str(r))


def test_summary_no_mismatch_when_equal() -> None:
    output = "[FAIL] a\n[FAIL] b\nFailed: 2"
    check("summary == enumerated -> None", tw.check_summary_mismatch(output) is None)


def test_summary_ignored_when_command_only_reads_text() -> None:
    output = "[FAIL] a\nFailed: 35"
    check(
        "grep of a doc is not a runner",
        tw.check_summary_mismatch(output, 'grep -n "Failed:" x.md') is None,
    )
    check(
        "an issue body quoting the count is not a runner",
        tw.check_summary_mismatch(output, "flowos issue get 10776 | sed -n 14,60p")
        is None,
    )
    check(
        "a chained runner still fires",
        tw.check_summary_mismatch(output, "cd x && dotnet test") is not None,
    )
    check(
        "a runner still fires",
        tw.check_summary_mismatch(output, "dotnet test") is not None,
    )


def test_summary_no_marker_present() -> None:
    check("no 'Failed:' marker -> None", tw.check_summary_mismatch("all good") is None)


# --- subprocess: channel, trigger, control (silence below cap), fail-open ---


def _run(payload: dict, tmpdir: str) -> subprocess.CompletedProcess:
    return subprocess.run(
        [sys.executable, str(MODULE_PATH)],
        input=json.dumps(payload),
        env={"TMPDIR": tmpdir, "PATH": "/usr/bin:/bin"},
        capture_output=True,
        text=True,
        timeout=30,
    )


def _payload(session: str, command: str, stdout: str) -> dict:
    return {
        "session_id": session,
        "tool_input": {"command": command},
        "tool_response": {"stdout": stdout},
    }


def test_subprocess_at_cap_emits_additionalcontext() -> None:
    with tempfile.TemporaryDirectory() as d:
        stdout = "\n".join(f"line{i}" for i in range(6))
        r = _run(_payload("s1", "ls -la ~/.flowos/ | head -6", stdout), d)
        check("exit 0", r.returncode == 0, r.stderr)
        try:
            out = json.loads(r.stdout)
        except Exception as e:
            check("stdout is JSON", False, f"{e}: {r.stdout!r}")
            return
        hso = out.get("hookSpecificOutput", {})
        check(
            "channel = hookSpecificOutput",
            isinstance(hso, dict) and bool(hso),
            str(out),
        )
        check("hookEventName = PostToolUse", hso.get("hookEventName") == "PostToolUse")
        check(
            "additionalContext names the cap",
            "6 lines" in (hso.get("additionalContext") or ""),
            str(hso),
        )


# THE CONTROL: without this, nothing proves the hook discriminates at all.
def test_subprocess_below_cap_silent() -> None:
    with tempfile.TemporaryDirectory() as d:
        stdout = "\n".join(
            f"line{i}" for i in range(3)
        )  # 3 lines, cap is 6 -> below cap
        r = _run(_payload("s2", "ls -la ~/.flowos/ | head -6", stdout), d)
        check("exit 0", r.returncode == 0, r.stderr)
        check("below cap -> silent", r.stdout.strip() == "", repr(r.stdout))


def test_subprocess_uncapped_command_silent() -> None:
    with tempfile.TemporaryDirectory() as d:
        r = _run(_payload("s3", "grep -rn foo .", "match1\nmatch2"), d)
        check("uncapped command -> silent", r.stdout.strip() == "", repr(r.stdout))


def test_subprocess_non_set_producing_at_cap_silent() -> None:
    # cat | head -20: a completeness claim was never at risk, so this must stay silent even
    # though the line count happens to equal the cap.
    with tempfile.TemporaryDirectory() as d:
        stdout = "\n".join(f"line{i}" for i in range(20))
        r = _run(_payload("s4", "cat file.txt | head -20", stdout), d)
        check(
            "cat | head at cap -> still silent", r.stdout.strip() == "", repr(r.stdout)
        )


def test_subprocess_summary_mismatch_emits() -> None:
    with tempfile.TemporaryDirectory() as d:
        stdout = "[FAIL] a\n[FAIL] b\n[FAIL] c\nFailed: 35, Passed: 20"
        r = _run(_payload("s5", "dotnet test", stdout), d)
        ctx = json.loads(r.stdout)["hookSpecificOutput"]["additionalContext"]
        check("summary mismatch names both figures", "35" in ctx and "3" in ctx, ctx)


def test_subprocess_dedup_same_command_once() -> None:
    with tempfile.TemporaryDirectory() as d:
        stdout = "\n".join(f"line{i}" for i in range(6))
        cmd = "ls -la ~/.flowos/ | head -6"
        first = _run(_payload("dup", cmd, stdout), d)
        second = _run(_payload("dup", cmd, stdout), d)
        check("first fires", first.stdout.strip() != "", repr(first.stdout))
        check(
            "repeat of same command silent",
            second.stdout.strip() == "",
            repr(second.stdout),
        )


def test_subprocess_never_reruns_the_command() -> None:
    # A command whose execution would be observable (writing a marker file) must never actually
    # run again inside the hook — only the reported shape (line count) matters.
    with tempfile.TemporaryDirectory() as d:
        marker = Path(d) / "would-not-exist-unless-rerun"
        stdout = "\n".join(f"line{i}" for i in range(6))
        cmd = f"touch {marker} && ls -la ~/.flowos/ | head -6"
        _run(_payload("s6", cmd, stdout), d)
        check("hook did not execute the observed command", not marker.exists())


def test_subprocess_bad_stdin_failopen() -> None:
    with tempfile.TemporaryDirectory() as d:
        r = subprocess.run(
            [sys.executable, str(MODULE_PATH)],
            input="not json{{{",
            env={"TMPDIR": d, "PATH": "/usr/bin:/bin"},
            capture_output=True,
            text=True,
            timeout=30,
        )
        check("bad stdin exit 0", r.returncode == 0, r.stderr)
        check("bad stdin silent", r.stdout.strip() == "", repr(r.stdout))


def test_report_reflects_counts() -> None:
    with tempfile.TemporaryDirectory() as d:
        stdout = "\n".join(f"line{i}" for i in range(6))
        _run(_payload("rep", "ls -la ~/.flowos/ | head -6", stdout), d)
        _run(_payload("rep", "git status", "clean"), d)
        r = subprocess.run(
            [sys.executable, str(MODULE_PATH), "--report", "rep"],
            env={"TMPDIR": d, "PATH": "/usr/bin:/bin"},
            capture_output=True,
            text=True,
            timeout=30,
        )
        check("report exit 0", r.returncode == 0, r.stderr)
        check(
            "report counts 2 invocations",
            "Bash commands seen:              2" in r.stdout,
            r.stdout,
        )
        check(
            "report counts 1 cap fire",
            "cap fired (line count == N):     1" in r.stdout,
            r.stdout,
        )


def test_chained_command_is_not_judged_by_a_later_cap() -> None:
    state = {}
    out = tw.handle(
        {
            "tool_input": {"command": "gh label list; gh pr view 1 | head -3"},
            "tool_response": {"stdout": "a\nb\nc"},
            "_state": state,
        }
    )
    check("chained command stays silent", out is None)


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
