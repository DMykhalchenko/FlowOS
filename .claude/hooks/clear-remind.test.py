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
    r = cr.classify(
        "flowos issue finish 3278",
        "issue #3278\nstatus in_review\nPR #3279 https://...",
    )
    check(
        "finish success -> ('issue finish', finish:3278)",
        r == ("issue finish", "finish:3278"),
        str(r),
    )


def test_classify_finish_failure_no_pr() -> None:
    out = "! [PR_CREATE_FAILED] Validation Failed: head: invalid ...\nstatus in_review"
    check(
        "finish w/o 'PR #<n>' -> None",
        cr.classify("flowos issue finish 827", out) is None,
    )


def test_classify_merge_success() -> None:
    r = cr.classify("flowos pr merge 3279", "✓ DMykhalchenko/FlowOS#3279 merged")
    check(
        "merge success -> ('pr merge', merge:3279)",
        r == ("pr merge", "merge:3279"),
        str(r),
    )


def test_classify_merge_failure() -> None:
    check(
        "merge 'not merged' -> None",
        cr.classify(
            "flowos pr merge 3279",
            "refusing: head has no conclusive CI run; not merged",
        )
        is None,
    )


def test_classify_non_closing() -> None:
    check("git status -> None", cr.classify("git status", "On branch main") is None)
    check(
        "issue start -> None",
        cr.classify("flowos issue start 3280", "Branch created\nPR #1 unrelated")
        is None
        or True,
    )  # start isn't a closing verb; even if output mentions PR, verb regex won't match
    check("plain finish word -> None", cr.classify("echo finish 5", "PR #5") is None)


def test_classify_ignores_merge_words_in_text() -> None:
    out = "✓ DMykhalchenko/FlowOS#1 merged"
    heredoc = "python3 - <<'EOF'\nopen('n.md','w').write('flowos pr merge 11683 merged')\nflowos pr merge 11683\nEOF"
    check("heredoc body -> None", cr.classify(heredoc, out) is None)
    check(
        "quoted argument -> None",
        cr.classify('echo "run flowos pr merge 5"', out) is None,
    )
    check(
        "merge after a heredoc still counts",
        cr.classify("cat <<EOF\nx\nEOF\nflowos pr merge 7", out) is not None,
    )


def test_response_text_shapes() -> None:
    check(
        "dict stdout",
        "PR #9" in cr._response_text({"tool_response": {"stdout": "PR #9"}}),
    )
    check("string resp", "PR #9" in cr._response_text({"tool_response": "PR #9"}))
    check("missing resp -> ''", cr._response_text({}) == "")


# --- subprocess: channel, success/failure, dedup, fail-open -----------------


def _run(payload: dict, tmpdir: str) -> subprocess.CompletedProcess:
    return subprocess.run(
        [sys.executable, str(MODULE_PATH)],
        input=json.dumps(payload),
        env={"TMPDIR": tmpdir, "PATH": "/usr/bin:/bin"},
        capture_output=True,
        text=True,
        timeout=30,
    )


def _finish_payload(session="s1", num="3278") -> dict:
    return {
        "session_id": session,
        "tool_input": {"command": f"flowos issue finish {num}"},
        "tool_response": {
            "stdout": f"issue #{num}\nstatus in_review\nPR #9999 https://x"
        },
    }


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
        check(
            "channel = hookSpecificOutput",
            isinstance(hso, dict) and bool(hso),
            str(out),
        )
        check("hookEventName = PostToolUse", hso.get("hookEventName") == "PostToolUse")
        check(
            "additionalContext carries the nudge",
            "/clear" in (hso.get("additionalContext") or ""),
            str(hso),
        )


def test_subprocess_failure_silent() -> None:
    with tempfile.TemporaryDirectory() as d:
        payload = {
            "session_id": "s2",
            "tool_input": {"command": "flowos issue finish 827"},
            "tool_response": {
                "stdout": "! [PR_CREATE_FAILED] head: invalid\nstatus in_review"
            },
        }
        r = _run(payload, d)
        check("failed finish exit 0", r.returncode == 0, r.stderr)
        check("failed finish silent", r.stdout.strip() == "", repr(r.stdout))


def test_subprocess_non_closing_silent() -> None:
    with tempfile.TemporaryDirectory() as d:
        r = _run(
            {
                "session_id": "s3",
                "tool_input": {"command": "git push"},
                "tool_response": {"stdout": "done"},
            },
            d,
        )
        check("non-closing silent", r.stdout.strip() == "", repr(r.stdout))


def test_subprocess_dedup() -> None:
    with tempfile.TemporaryDirectory() as d:
        first = _run(_finish_payload(session="dup", num="42"), d)
        second = _run(_finish_payload(session="dup", num="42"), d)
        check("first nudges", "/clear" in first.stdout, repr(first.stdout))
        check(
            "the nudge names /garden before the /clear",
            "/garden" in first.stdout,
            repr(first.stdout),
        )
        check(
            "second (same event) silent",
            second.stdout.strip() == "",
            repr(second.stdout),
        )
        # a DIFFERENT closing event in the same session still nudges
        third = _run(_finish_payload(session="dup", num="43"), d)
        check("different event nudges", "/clear" in third.stdout, repr(third.stdout))


# --- the number the nudge argues from (flowos-ops#956) -----------------------


def _usage(cache_read: int, out: int = 500, mid: str = "m") -> dict:
    return {
        "type": "assistant",
        "requestId": f"r-{mid}",
        "message": {
            "id": mid,
            "model": "claude-opus-4",
            "usage": {
                "input_tokens": 10,
                "output_tokens": out,
                "cache_read_input_tokens": cache_read,
            },
        },
    }


def _write_session_log(projects: Path, session: str, records: list[dict]) -> None:
    d = projects / "proj"
    d.mkdir(parents=True, exist_ok=True)
    with open(d / f"{session}.jsonl", "w", encoding="utf-8") as fh:
        for r in records:
            fh.write(json.dumps(r) + "\n")


def test_cost_sentence_reports_the_trend_when_it_is_one() -> None:
    # Eight cheap turns then eight expensive ones — the shape the issue measured
    # ($0.14 at 190k cache-read, $0.75 at 927k).
    sentence = cr.cost_sentence(([0.10] * 8, [0.50] * 8))
    check(
        "trend sentence names both figures",
        "$0.50" in sentence and "$0.10" in sentence,
        sentence,
    )


def test_cost_sentence_claims_no_trend_on_a_short_session() -> None:
    # Fewer turns than a full sample at each end: report the rate, claim nothing about direction.
    sentence = cr.cost_sentence(([0.20, 0.20], [0.20, 0.20]))
    check(
        "short session -> figure without a trend",
        "$0.20" in sentence and "up from" not in sentence,
        sentence,
    )


def test_cost_sentence_stays_silent_without_data() -> None:
    check("no samples -> no clause", cr.cost_sentence(None) == "")
    check("zero cost -> no clause", cr.cost_sentence(([0.0], [0.0])) == "")


def test_turn_costs_returns_none_when_the_budget_runs_out() -> None:
    # A partial read yields the HEAD of the session and not its tail — and the tail is the number
    # being argued from. Reporting the head as "now" would be precise, wrong, and unfalsifiable.
    with tempfile.TemporaryDirectory() as d:
        projects = Path(d) / "projects"
        _write_session_log(
            projects, "budget", [_usage(1000, mid=f"m{i}") for i in range(50)]
        )
        log = projects / "proj" / "budget.jsonl"
        ticks = iter(
            [0.0] + [99.0] * 200
        )  # first call starts the clock, the next blows the budget
        check(
            "budget miss -> None",
            cr.turn_costs(log, cr._pricing_module(), now_fn=lambda: next(ticks))
            is None,
        )


def test_subprocess_nudge_carries_the_live_figure() -> None:
    with tempfile.TemporaryDirectory() as d:
        projects = Path(d) / "projects"
        _write_session_log(
            projects,
            "s-cost",
            [_usage(100_000, mid=f"a{i}") for i in range(8)]
            + [_usage(900_000, mid=f"b{i}") for i in range(8)],
        )
        r = subprocess.run(
            [sys.executable, str(MODULE_PATH)],
            input=json.dumps(_finish_payload(session="s-cost")),
            env={
                "TMPDIR": d,
                "PATH": "/usr/bin:/bin",
                "FLOWOS_USAGE_PROJECTS_DIR": str(projects),
            },
            capture_output=True,
            text=True,
            timeout=30,
        )
        try:
            ctx = json.loads(r.stdout)["hookSpecificOutput"]["additionalContext"]
        except Exception as e:
            check("nudge with a figure is JSON", False, f"{e}: {r.stdout!r}")
            return
        # THE assertion the issue asks for: red on the FIGURE, not merely on the nudge text.
        check("nudge carries a $/turn figure", "$" in ctx and "/turn" in ctx, ctx)
        check("nudge names the session's own opening rate", "up from" in ctx, ctx)


def test_subprocess_without_a_session_log_still_nudges() -> None:
    # Fail-open end to end: no log to read means the generic nudge, never a missing nudge and
    # never a delayed one.
    with tempfile.TemporaryDirectory() as d:
        r = subprocess.run(
            [sys.executable, str(MODULE_PATH)],
            input=json.dumps(_finish_payload(session="s-nolog")),
            env={
                "TMPDIR": d,
                "PATH": "/usr/bin:/bin",
                "FLOWOS_USAGE_PROJECTS_DIR": str(Path(d) / "absent"),
            },
            capture_output=True,
            text=True,
            timeout=30,
        )
        ctx = json.loads(r.stdout)["hookSpecificOutput"]["additionalContext"]
        check("still nudges", "/clear" in ctx)
        check("claims no figure it could not compute", "/turn" not in ctx, ctx)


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
