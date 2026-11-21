#!/usr/bin/env python3
"""Tests for stage-hint.py — one hint per lifecycle stage per session, only after the command succeeded."""

import importlib.util
import json
import os
import pathlib
import subprocess
import sys
import tempfile

HOOK = pathlib.Path(__file__).with_name("stage-hint.py")
_spec = importlib.util.spec_from_file_location("stage_hint", HOOK)
sh = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(sh)

failures = []


def check(name, ok):
    print(("  ✓ " if ok else "  ✗ ") + name)
    if not ok:
        failures.append(name)


def payload(cmd, out):
    return {
        "tool_input": {"command": cmd},
        "tool_response": {"stdout": out},
        "cwd": "/nonexistent",
    }


def text(r):
    return r["hookSpecificOutput"]["additionalContext"] if r else ""


os.environ["TMPDIR"] = tempfile.mkdtemp()
s = {}
r = sh.handle(payload("flowos issue start 42", "Branch task/x-42 created\n"), s)
check(
    "start speaks and names the issue",
    r is not None and "#42" in text(r) and "-s" in text(r),
)
check(
    "start speaks once",
    sh.handle(payload("flowos issue start 43", "Branch y created"), s) is None,
)

s = {}
r = sh.handle(
    payload('git commit -s -m "x"', "[task/a-9 1a2b3c4] x\n 1 file changed"), s
)
check(
    "commit hint says push and push-before-PR",
    r is not None and "git push -u origin HEAD" in text(r) and "stranded" in text(r),
)
check(
    "a failed commit is silent",
    sh.handle(payload("git commit -m x", "error: nothing to commit"), {}) is None,
)
check(
    "commit speaks once",
    sh.handle(payload("git commit -m x", "[b 1a2b3c4] y"), s) is None,
)

r = sh.handle(
    payload("git push -u origin HEAD", "remote: ...\n * [new branch] HEAD -> b"), {}
)
check("push hint says open the PR", r is not None and "flowos pr open" in text(r))
check(
    "push hint asks what was found along the way: in scope or filed (flowos-ops#2887)",
    r is not None
    and "found along the way" in text(r)
    and "`## Found along the way`" in text(r)
    and "filed" in text(r),
)
check(
    "a rejected push is silent",
    sh.handle(payload("git push", "! [rejected] ✗ failed"), {}) is None,
)

r = sh.handle(payload("flowos pr open --issue 5 --title t", "PR #77: https://x"), {})
check(
    "pr hint says do not poll and merge via flowos",
    r is not None and "Do not poll" in text(r) and "flowos pr merge" in text(r),
)
check("issue finish is the pr stage", sh.stage_of("flowos issue finish 5") == "pr")

for cmd in (
    "git status",
    "flowos issue get 4",
    'echo "git commit"',
    "git log --oneline",
):
    check(f"not a stage: {cmd}", sh.stage_of(cmd) is None)
check(
    "a chained commit is seen",
    sh.stage_of("git add a && git commit -s -m x") == "commit",
)


def run(inp, tmp):
    env = dict(os.environ, TMPDIR=tmp)
    return subprocess.run(
        [sys.executable, str(HOOK)], input=inp, capture_output=True, text=True, env=env
    )


with tempfile.TemporaryDirectory() as tmp:
    p = json.dumps(
        {"session_id": "s1", **payload("flowos issue start 8", "Branch b created")}
    )
    r1 = run(p, tmp)
    check(
        "subprocess emits JSON additionalContext",
        "additionalContext" in r1.stdout and r1.returncode == 0,
    )
    check("subprocess is silent the second time", run(p, tmp).stdout.strip() == "")
    check("garbage stdin fails open", run("not json", tmp).returncode == 0)
    check(
        "--report counts the stage",
        "start=1" in run("", tmp).stdout
        or "start=1"
        in subprocess.run(
            [sys.executable, str(HOOK), "--report"],
            capture_output=True,
            text=True,
            env=dict(os.environ, TMPDIR=tmp),
        ).stdout,
    )

# A parallel handler reads the state file BEFORE the first one wrote it, so it holds an EMPTY state.
# Simulated deterministically: same session, two fresh states, the second must stay silent.
os.environ["TMPDIR"] = tempfile.mkdtemp()
pl = {"session_id": "race", **payload("flowos pr open --issue 5", "PR #7: x")}
first = sh.handle(pl, {})
second = sh.handle(pl, {})
check(
    "a handler with a stale empty state does not speak twice",
    first is not None and second is None,
)
check(
    "claim() is granted exactly once",
    sh.claim("c1", "push") is True and sh.claim("c1", "push") is False,
)

# --- WIP note: a fake `flowos` on PATH prints the boxed table the real one does -----------------
TABLE = """┌───────┬──────────────────────────────────────┬─────────────┬──────┬──────────┐
│     # │ Title                                │ Status      │ Type │ Taken by │
├───────┼──────────────────────────────────────┼─────────────┼──────┼──────────┤
{rows}└───────┴──────────────────────────────────────┴─────────────┴──────┴──────────┘
"""


def row(num, who, wrapped=True):
    r = f"│ {num:5d} │ [Task] something that is long enou   │ in_progress │ task │ {who:<8} │\n"
    if wrapped:
        r += "│       │ gh to wrap...                        │             │      │          │\n"
    return r


def with_fake_flowos(rows, fn):
    d = tempfile.mkdtemp()
    script = pathlib.Path(d, "flowos")
    script.write_text("#!/bin/sh\ncat <<'EOF'\n" + TABLE.format(rows=rows) + "EOF\n")
    script.chmod(0o755)
    old = os.environ["PATH"]
    os.environ["PATH"] = d + os.pathsep + old
    try:
        return fn()
    finally:
        os.environ["PATH"] = old


three = row(1, "Brushka") + row(2, "Brushka") + row(3, "Brushka") + row(4, "Tesseract")
check(
    "3 held by the holder of #2 -> counted as 3",
    with_fake_flowos(three, lambda: sh.held_count(2)) == 3,
)
check(
    "a peer's single row is 1", with_fake_flowos(three, lambda: sh.held_count(4)) == 1
)
check(
    "an issue not in the list cannot be told",
    with_fake_flowos(three, lambda: sh.held_count(99)) is None,
)
check(
    "at 3/3 the note says park/release and the doc",
    all(
        w in with_fake_flowos(three, lambda: sh.wip_note(1))
        for w in ("3/3", "block", "release", "wip-limit.md")
    ),
)
two = row(1, "Brushka") + row(2, "Brushka")
check(
    "at 2/3 the note is there (the next start fills it)",
    "2/3" in with_fake_flowos(two, lambda: sh.wip_note(1)),
)
one = row(1, "Brushka") + row(4, "Tesseract")
check("at 1/3 it stays silent", with_fake_flowos(one, lambda: sh.wip_note(1)) == "")
check("no issue number -> silent", sh.wip_note(None) == "")


def _env_seen_by_flowos(call):
    """Run `call` with FLOWOS_OUTPUT=plain in the environment and subprocess.run stubbed; return the env the hook handed to flowos (None when it passed none)."""
    seen = {}

    def fake(*args, **kwargs):
        seen["env"] = kwargs.get("env")
        return subprocess.CompletedProcess(args, 0, stdout="", stderr="")

    real_run, real_env = subprocess.run, os.environ.get("FLOWOS_OUTPUT")
    subprocess.run, os.environ["FLOWOS_OUTPUT"] = fake, "plain"
    try:
        call()
    finally:
        subprocess.run = real_run
        if real_env is None:
            del os.environ["FLOWOS_OUTPUT"]
        else:
            os.environ["FLOWOS_OUTPUT"] = real_env
    return seen.get("env")


seen = _env_seen_by_flowos(lambda: sh.wip_note(1))
check(
    "flowos is run with FLOWOS_OUTPUT=decorated even when the session says plain (the hook reads boxed output, flowos-ops#2928)",
    seen is not None and seen.get("FLOWOS_OUTPUT") == "decorated" and "PATH" in seen,
)

print("\nALL PASSED" if not failures else f"\n{len(failures)} FAILED")
sys.exit(1 if failures else 0)
