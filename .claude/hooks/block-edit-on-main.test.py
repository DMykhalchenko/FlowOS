#!/usr/bin/env python3
"""Tests for block-edit-on-main.py — #734.

The old shell guard skipped every file outside the SESSION's repository, so in a
multi-repo session an edit to another repo was not mis-judged but exempt entirely.
The decisive case below — a repo that is not the session's, standing on main — is
the one the previous design could not express at all, and the one that mattered:
a commit reached this repo's main that way on 2026-07-19.
"""

import importlib.util
import os
import pathlib
import subprocess
import sys
import tempfile

_spec = importlib.util.spec_from_file_location(
    "block_edit_on_main", pathlib.Path(__file__).with_name("block-edit-on-main.py")
)
guard = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(guard)

FAILURES = []


def check(name, condition):
    if condition:
        print(f"  ok   {name}")
    else:
        print(f"  FAIL {name}")
        FAILURES.append(name)


def make_repo(parent, name, branch):
    root = os.path.join(parent, name)
    os.makedirs(root, exist_ok=True)

    def run(*a):
        return subprocess.run(a, cwd=root, capture_output=True)

    run("git", "init", "-q", "-b", branch, ".")
    run("git", "config", "user.email", "t@example.com")
    run("git", "config", "user.name", "t")
    with open(os.path.join(root, "file.txt"), "w") as fh:
        fh.write("x\n")
    with open(os.path.join(root, ".gitignore"), "w") as fh:
        fh.write("ignored/\n")
    run("git", "add", "-A")
    run("git", "commit", "-q", "-m", "init")
    return root


with tempfile.TemporaryDirectory() as tmp:
    session_repo = make_repo(tmp, "session-repo", "feature/work-1")
    other_repo = make_repo(tmp, "other-repo", "main")
    other_feature = make_repo(tmp, "other-feature", "fix/thing-2")

    print("the case the old design could not express (#734)")
    # Session repo is on a feature branch; the EDITED file lives in a different repo
    # standing on main. The old guard exited 0 because the path was outside the
    # session's repo_root. This is how a commit reached flowos-ops main.
    code, msg = guard.decide(os.path.join(other_repo, "file.txt"), session_repo)
    check("editing a file in ANOTHER repo standing on main is blocked", code == 2)
    check("the message names the repo, not just the file", "other-repo" in msg)

    print("\nthe repo comes from the FILE, not from the session")
    code, _ = guard.decide(os.path.join(other_feature, "file.txt"), session_repo)
    check("another repo on a feature branch is allowed", code == 0)
    # And the inverse of the original defect: the session repo being on main must not
    # block an edit to a different repo that is on a feature branch.
    code, _ = guard.decide(os.path.join(other_feature, "file.txt"), other_repo)
    check("session repo on main does not block an edit elsewhere", code == 0)

    print("\nthe original behaviour still holds for the session's own repo")
    code, _ = guard.decide(os.path.join(other_repo, "file.txt"), other_repo)
    check("editing this repo's file while on main is blocked", code == 2)
    code, _ = guard.decide(os.path.join(session_repo, "file.txt"), session_repo)
    check("editing this repo's file on a feature branch is allowed", code == 0)

    print("\nescape hatch and exemptions")
    os.environ["FLOWOS_ALLOW_MAIN_EDIT"] = "1"
    code, msg = guard.decide(os.path.join(other_repo, "file.txt"), session_repo)
    check("FLOWOS_ALLOW_MAIN_EDIT=1 allows the edit", code == 0 and "allowing" in msg)
    del os.environ["FLOWOS_ALLOW_MAIN_EDIT"]

    ignored = os.path.join(other_repo, "ignored", "scratch.txt")
    os.makedirs(os.path.dirname(ignored), exist_ok=True)
    with open(ignored, "w") as fh:
        fh.write("x\n")
    code, _ = guard.decide(ignored, session_repo)
    check("gitignored paths are never policed", code == 0)

    code, _ = guard.decide(os.path.join(tmp, "not-a-repo.txt"), session_repo)
    check("a file outside any repository is not policed", code == 0)

    code, _ = guard.decide("", session_repo)
    check("no path decides nothing", code == 0)

print()
if FAILURES:
    print(f"{len(FAILURES)} failing: {', '.join(FAILURES)}")
    sys.exit(1)
print("all passed")
