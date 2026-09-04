#!/usr/bin/env python3
"""Regression tests for git-add-guard.py. Run: python3 git-add-guard.test.py

Two layers: (1) matcher cases assert whether a command gets rewritten at all, and
(2) a functional case actually runs the rewritten command in a scratch git repo to
prove a bad pathspec among good ones no longer swallows the good ones.
"""

import importlib.util
import os
import pathlib
import subprocess
import sys
import tempfile

_spec = importlib.util.spec_from_file_location(
    "git_add_guard", pathlib.Path(__file__).with_name("git-add-guard.py")
)
guard = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(guard)

# GIT_DIR/GIT_INDEX_FILE/GIT_WORK_TREE/GIT_CONFIG_PARAMETERS leak from the caller's
# environment into the throwaway repo below unless scrubbed (flowos-ops#1679). Mirrors
# flowos-edit-guard.test.py's `_staged_scan_cases()`.
_GIT_ENV = {k: v for k, v in os.environ.items() if not k.startswith("GIT_")}
_GIT_ENV["GIT_CONFIG_GLOBAL"] = os.devnull
_GIT_ENV["GIT_CONFIG_SYSTEM"] = os.devnull


def rewrites(command):
    return guard.rewritten_command(command) is not None


# (command, should_rewrite)
CASES = [
    # --- must REWRITE ---
    ("git add a.txt b.txt", True),
    ("git add a.txt b.txt c.txt", True),
    ("git add docs/a.md docs/b.md", True),
    # --- must NOT rewrite ---
    ("git add file.txt", False),  # single path — no partial-failure risk
    ("git add .", False),  # wildcard form
    ("git add -A", False),
    ("git add --all", False),
    ("git add -u", False),
    ("git add -p", False),  # interactive — never rewrite
    ("git add -f a.txt b.txt", False),  # a flag present — conservative, skip
    (
        "git add a.txt b.txt && git commit -m x",
        False,
    ),  # chained — unsafe to rewrite a sub-part
    ("git add a.txt b.txt | cat", False),  # piped
    ("git add a.txt b.txt; echo done", False),  # sequenced
    ("FLOWOS_GUARD_OFF=1 git add a.txt b.txt", False),  # escape hatch
    ("git add", False),  # no paths at all
    ("git status", False),  # not git add
    (
        "git commit -m 'git add a.txt b.txt'",
        False,
    ),  # quoted mention, not a real invocation
]

# (command, expect_rewrite, unrelated_lines_that_must_survive_verbatim) — multi-line tool calls (#2572)
MULTILINE_CASES = [
    (
        'git add a.txt b.txt\nflowos commit "fix(web): thing (#2454)"',
        True,
        ['flowos commit "fix(web): thing (#2454)"'],
    ),
    (
        "echo start\ngit add a.txt b.txt\necho done",
        True,
        ["echo start", "echo done"],
    ),
    ("echo hello\necho world", False, []),  # no risky line at all — no rewrite
]


def run_matcher_cases():
    failures = []
    for command, expected in CASES:
        actual = rewrites(command)
        mark = "✓" if actual == expected else "✗"
        verb = "REWRITE" if expected else "leave alone"
        print(f"  {mark} [{verb}] {command}")
        if actual != expected:
            failures.append((command, expected, actual))
    return failures


def run_multiline_cases():
    """A multi-line tool call must rewrite only the git-add line, leaving every
    other line — including one carrying its own parentheses/quotes — untouched (#2572)."""
    failures = []
    for command, expected, unrelated_lines in MULTILINE_CASES:
        rewritten = guard.rewritten_command(command)
        actual = rewritten is not None
        mark = "✓" if actual == expected else "✗"
        verb = "REWRITE" if expected else "leave alone"
        print(f"  {mark} [{verb}, multiline] {command!r}")
        if actual != expected:
            failures.append((command, expected, actual))
            continue
        if expected:
            surviving = rewritten.split("\n")
            for line in unrelated_lines:
                if line not in surviving:
                    print(
                        f"  ✗ unrelated line was altered/lost: {line!r} not in {rewritten!r}"
                    )
                    failures.append((command, "unrelated line preserved", "altered"))
    return failures


def run_functional_case():
    """A bad pathspec among good ones should still stage the good ones and exit non-zero."""
    with tempfile.TemporaryDirectory() as tmp:
        subprocess.run(["git", "init", "-q"], cwd=tmp, check=True, env=_GIT_ENV)
        subprocess.run(
            ["git", "config", "user.email", "t@example.com"],
            cwd=tmp,
            check=True,
            env=_GIT_ENV,
        )
        subprocess.run(
            ["git", "config", "user.name", "t"], cwd=tmp, check=True, env=_GIT_ENV
        )
        (pathlib.Path(tmp) / "good1.txt").write_text("1")
        (pathlib.Path(tmp) / "good2.txt").write_text("2")
        # missing.txt deliberately does not exist — the stale-pathspec case.

        rewritten = guard.rewritten_command("git add good1.txt good2.txt missing.txt")
        assert rewritten is not None, "expected a rewrite for this shape"

        result = subprocess.run(
            ["bash", "-c", rewritten],
            cwd=tmp,
            capture_output=True,
            text=True,
            env=_GIT_ENV,
        )
        staged = subprocess.run(
            ["git", "diff", "--cached", "--name-only"],
            cwd=tmp,
            capture_output=True,
            text=True,
            env=_GIT_ENV,
        ).stdout.split()

        ok = True
        if result.returncode == 0:
            print("  ✗ expected non-zero exit when a pathspec fails, got 0")
            ok = False
        if sorted(staged) != ["good1.txt", "good2.txt"]:
            print(f"  ✗ expected good1.txt+good2.txt staged, got {staged}")
            ok = False
        if "GIT-ADD-GUARD" not in result.stderr:
            print("  ✗ expected a GIT-ADD-GUARD marker in stderr")
            ok = False
        if ok:
            print(
                "  ✓ [functional] bad pathspec among good ones: good ones staged, exit != 0, marker printed"
            )
        return [] if ok else [("functional", True, False)]


def run():
    failures = run_matcher_cases()
    failures += run_multiline_cases()
    failures += run_functional_case()
    total = len(CASES) + len(MULTILINE_CASES) + 1
    print(f"\n{total - len(failures)}/{total} passed")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
