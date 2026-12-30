#!/usr/bin/env python3
"""Tests for block-edit-on-main.py — #734.

The old shell guard skipped every file outside the SESSION's repository, so in a
multi-repo session an edit to another repo was not mis-judged but exempt entirely.
The decisive case below — a repo that is not the session's, standing on main — is
the one the previous design could not express at all, and the one that mattered:
a commit reached this repo's main that way on 2026-07-19.
"""

import importlib.util
import json
import os
import pathlib
import subprocess
import sys
import tempfile

# GIT_DIR, GIT_INDEX_FILE, GIT_WORK_TREE and GIT_CONFIG_PARAMETERS are read from the
# environment by every `git` subprocess below AND by guard.decide()'s own internal calls
# (repo_root_for/current_branch/is_ignored) — decide() is invoked in-process here, so its
# subprocess.run() calls inherit THIS process's os.environ, not some already-scrubbed one.
# Anything the caller has set (e.g. `git -c core.hooksPath=... commit`, the normal way to
# test a hook change) leaks into every throwaway repo this suite builds (flowos-ops#1679).
# GIT_CONFIG_GLOBAL/SYSTEM pinned to /dev/null so the developer's own git config cannot
# decide a result either. Mirrors flowos-edit-guard.test.py's `_staged_scan_cases()`.
for _k in [k for k in os.environ if k.startswith("GIT_")]:
    del os.environ[_k]
os.environ["GIT_CONFIG_GLOBAL"] = os.devnull
os.environ["GIT_CONFIG_SYSTEM"] = os.devnull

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


def run_control_case():
    """A control proving this suite can still fail (flowos-ops#1679's second DoD item):
    monkeypatch decide() to a stub that never blocks, and confirm the "blocked" case now
    reports a mismatch instead of the env-scrubbing above having made every assertion
    vacuously true regardless of the guard's actual logic.
    """
    real_decide = guard.decide
    guard.decide = lambda path, cwd: (0, "broken stub: never blocks")
    try:
        with tempfile.TemporaryDirectory() as ctrl_tmp:
            os.environ["GIT_CEILING_DIRECTORIES"] = os.path.dirname(ctrl_tmp)
            repo = make_repo(ctrl_tmp, "control-repo", "main")
            code, _ = guard.decide(os.path.join(repo, "file.txt"), repo)
            return code != 2  # expected 2 (blocked); the broken stub returns 0
    finally:
        guard.decide = real_decide


with tempfile.TemporaryDirectory() as tmp:
    # A hook-invoked run may have TEMP/TMP redirected INSIDE this repo's working tree
    # (scripts/tooling/flowos-local-env.ps1 does this under the pre-commit hook), which
    # would make `tmp` resolve to THIS repo rather than "no repo" at all — pin the ceiling
    # so an upward `git rev-parse --show-toplevel` walk from inside `tmp` cannot cross into
    # whatever encloses it (flowos-ops#1679). The PARENT of `tmp`, not `tmp` itself — git
    # still walks one level past the ceiling directory itself.
    os.environ["GIT_CEILING_DIRECTORIES"] = os.path.dirname(tmp)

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

print("\nthe work context is this session's own (flowos-ops#3484)")


def write_json(path, value):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as fh:
        json.dump(value, fh)


with tempfile.TemporaryDirectory() as home:
    os.environ["GIT_CEILING_DIRECTORIES"] = os.path.dirname(home)
    saved = {
        k: os.environ.get(k)
        for k in ("HOME", "XDG_DATA_HOME", "CLAUDE_CODE_SESSION_ID")
    }
    os.environ["HOME"] = home
    os.environ.pop("XDG_DATA_HOME", None)
    os.environ.pop("CLAUDE_CODE_SESSION_ID", None)
    try:
        data = os.path.join(home, ".local", "share", "flowos-ops")
        write_json(
            os.path.join(home, ".config", "flowos-ops", "config.json"),
            {"displayName": "Host"},
        )
        write_json(
            os.path.join(data, "session-names", "s-second.json"),
            {"name": "Second Agent"},
        )
        write_json(os.path.join(data, "session-names", "s-host.json"), {"name": "Host"})

        own = os.path.join(data, "context-second-agent.json")
        shared = os.path.join(data, "context.json")
        check(
            "a session with its own name has its own file",
            guard.context_path("s-second") == own,
        )
        check(
            "the host identity has context.json", guard.context_path("s-host") == shared
        )
        check(
            "a session with no record has context.json",
            guard.context_path("s-unknown") == shared,
        )
        os.environ["CLAUDE_CODE_SESSION_ID"] = "s-second"
        check(
            "without a payload id the environment names the session",
            guard.context_path() == own,
        )
        del os.environ["CLAUDE_CODE_SESSION_ID"]

        repo = make_repo(home, "second-repo", "fix/thing-2")
        target = os.path.join(repo, "file.txt")
        write_json(shared, {"issueNumber": 9})
        write_json(own, {"issueNumber": 2})
        _, msg = guard.decide(target, repo, "s-second")
        check("the host's context does not warn a second session", msg == "")
        _, msg = guard.decide(target, repo, "s-host")
        check(
            "the host session is still told its context points elsewhere", "#9" in msg
        )

        os.environ["XDG_DATA_HOME"] = os.path.join(home, "xdg")
        check(
            "XDG_DATA_HOME moves the data root, as it does for the CLI",
            guard.context_path("s-unknown")
            == os.path.join(home, "xdg", "flowos-ops", "context.json"),
        )
    finally:
        for key, value in saved.items():
            os.environ.pop(key, None) if value is None else os.environ.update(
                {key: value}
            )

print("\ncontrol: a genuinely broken guard is still caught")
check("a broken guard (never blocks) is detected by this suite", run_control_case())

print()
if FAILURES:
    print(f"{len(FAILURES)} failing: {', '.join(FAILURES)}")
    sys.exit(1)
print("all passed")
