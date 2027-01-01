#!/usr/bin/env python3
"""Tests for danger-guard.py — driven as a subprocess against a throwaway git repository, so the branch- and tree-aware rules see real state."""

import importlib.util
import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path

HOOK = Path(__file__).with_name("danger-guard.py")
failures = []


def check(name, ok):
    print(("  ✓ " if ok else "  ✗ ") + name)
    if not ok:
        failures.append(name)


def sh(args, cwd, **kw):
    env = {
        **os.environ, "GIT_AUTHOR_NAME": "t", "GIT_AUTHOR_EMAIL": "t@example.test",
        "GIT_COMMITTER_NAME": "t", "GIT_COMMITTER_EMAIL": "t@example.test",
    }  # fmt: skip
    return subprocess.run(args, cwd=cwd, capture_output=True, text=True, env=env, **kw)


# The repository lives under the home directory, NOT under /tmp: /tmp is where rm -r is allowed, and a fixture inside it would make every rm look safe.
with (
    tempfile.TemporaryDirectory(dir=os.path.expanduser("~")) as tmp,
    tempfile.TemporaryDirectory() as state,
):
    bare = os.path.join(tmp, "origin.git")
    repo = os.path.join(tmp, "repo")
    sh(["git", "init", "-q", "--bare", "-b", "main", bare], tmp)
    sh(["git", "init", "-q", "-b", "main", repo], tmp)
    sh(["git", "remote", "add", "origin", bare], repo)
    Path(repo, "a.txt").write_text("a\n")
    sh(["git", "add", "."], repo)
    sh(["git", "commit", "-q", "-m", "init"], repo)
    sh(["git", "push", "-q", "-u", "origin", "main"], repo)
    for name in ("merged-old", "pushed-feat"):
        sh(["git", "branch", name], repo)
        sh(["git", "push", "-q", "origin", name], repo)
    sh(["git", "checkout", "-q", "-b", "unpushed"], repo)
    Path(repo, "u.txt").write_text("u\n")
    sh(["git", "add", "."], repo)
    sh(["git", "commit", "-q", "-m", "local only"], repo)
    sh(["git", "checkout", "-q", "-b", "feat"], repo)

    def run(command, cwd=repo, **env_extra):
        env = {**os.environ, "CLAUDE_PROJECT_DIR": repo, "TMPDIR": state, **env_extra}
        if "FLOWOS_DANGER_GUARD_OFF" not in env_extra:
            env.pop("FLOWOS_DANGER_GUARD_OFF", None)
        return subprocess.run(
            [sys.executable, str(HOOK)],
            input=json.dumps({"cwd": cwd, "tool_input": {"command": command}}),
            capture_output=True, text=True, env=env,
        )  # fmt: skip

    def refused(command, **kw):
        r = run(command, **kw)
        return r.returncode == 2 and "danger-guard" in r.stderr

    # A command on a second line is a command, not an operand of the first (flowos-ops#3505).
    root = "r" + "m -rf /"
    for command in (
        "echo hi\n" + root,
        "echo hi # don't\n" + root,
        "cat <<EOF > f && " + root + "\nbody\nEOF",
    ):
        check(f"refused: {command!r}", refused(command))
    check(
        "a quoted second line is text",
        not refused('git commit -m "notes\n' + root + '"'),
    )

    def dirty():
        Path(repo, "a.txt").write_text("changed\n")

    def clean():
        sh(["git", "checkout", "-q", "--", "."], repo)
        sh(["git", "clean", "-fdq"], repo)

    # ---- the tree is clean: what is safe on a feature branch -----------------------------------------------------
    clean()
    for command in (
        "git reset --hard",
        "git reset --hard origin/main",
        "git checkout -- .",
        "git restore .",
        "git clean -n",
        "git clean -nfd",
        "git clean --dry-run -fd",
        "git push --force-with-lease origin feat",
        "git push --force-with-lease",
        "git push --force-with-lease origin feat 2>&1",
        "git push --force-with-lease origin feat 2> err.txt",
        "git push origin feat >out 2>&1 | tail -3",
        "git push -u origin HEAD",
        "git push origin feat",
        "git push origin HEAD:feat",
        "git branch -d old",
        "git branch -D merged-old",
        "git branch -D pushed-feat",
        "git status",
        "git log --oneline",
        "git diff",
        "git stash",
        'git commit -m "never git reset --hard or rm -rf /"',
        "echo 'git push --force origin main'",
        "cat <<'EOF' > /tmp/n.md\nrm -rf /\ngit clean -fdx\nEOF",
        "gh pr list",
        "gh pr view 1",
        "gh api repos/o/r/pulls/1",
        "rm -rf /tmp/x /tmp/y",
        "rm -rf /tmp/scratch-dir",
        "rm -rf obj bin",
        "rm -rf tests/Unit/bin tests/Unit/obj node_modules",
        "rm -rf .tmp/flowos",
        "rm file.txt",
        "rm -f a.txt",
        "find /tmp/x -name '*.o' -delete",
        "find . -name '*.cs' -print",
        "dd if=/dev/zero of=/tmp/f bs=1 count=1",
        "chmod -R 755 ./build",
        "ls -la",
        "dotnet test",
    ):
        check(
            f"allowed (clean tree, feature branch): {command[:56]}",
            run(command).returncode == 0,
        )

    # ---- git clean -f of ONE explicit untracked file (flowos-ops#3115) -----------------------------------------------
    clean()
    Path(repo, "scratch.txt").write_text("s\n")
    Path(repo, "other.txt").write_text("o\n")
    Path(repo, "dir").mkdir()
    Path(repo, "dir", "inner.txt").write_text("i\n")
    for command in (
        "git clean -f -- scratch.txt",
        "git clean -f -- ./scratch.txt",
        "git clean --force -- scratch.txt",
        "git clean -fq -- scratch.txt",
        f"git clean -f -- {repo}/scratch.txt",
        "git clean -f -- dir/inner.txt",
        f"git -C {repo} clean -f -- scratch.txt",
    ):
        check(
            f"allowed (one untracked file): {command[:56]}",
            run(command).returncode == 0,
        )

    for command in (
        "git clean -f -- a.txt",  # tracked: the dry run lists nothing
        "git clean -f -- missing.txt",  # not there at all
        "git clean -f -- dir",  # a directory
        "git clean -f -- dir/",
        "git clean -fd -- scratch.txt",  # -d widens it
        "git clean -fx -- scratch.txt",
        "git clean -f -- scratch.txt other.txt",  # two paths
        "git clean -f -- '*.txt'",  # a glob
        "git clean -f -- scratch.*",
        "git clean -f -- .",
        "git clean -f scratch.txt",  # no `--`: the shape is not the named one
        "git clean -f",
    ):
        check(f"refused (not one untracked file): {command[:56]}", refused(command))

    # The refusal names a route that works.
    check(
        "the refusal names `git clean -f -- <that exact path>`",
        "git clean -f -- <that exact path>" in run("git clean -f").stderr,
    )
    clean()

    # ---- the destructive forms ---------------------------------------------------------------------------------
    for command in (
        "git clean -f",
        "git clean -fd",
        "git clean -fdx",
        "git clean -xfd",
        "git push --force origin feat",
        "git push -f origin feat",
        "git push origin +feat",
        "git push origin +HEAD:feat",
        "git push --force-with-lease origin main",
        "git push --force-with-lease origin HEAD:main",
        "git push origin --delete main",
        "git push origin :main",
        "git push -f origin master",
        "git push --force-with-lease origin pushed-feat",
        "git push --force-with-lease origin pushed-feat 2>&1",
        "git push --force-with-lease origin main 2>&1",
        "git branch -D main",
        "git branch -D feat",
        "git branch -D unpushed",
        "gh repo delete o/r --yes",
        "gh api -X DELETE repos/o/r",
        "gh api --method DELETE repos/o/r/git/refs/heads/main",
        "env rm -rf /home/x/project",
        "sudo rm -rf /etc",
        "bash -c 'rm -rf src'",
        "timeout 5 rm -rf ./src",
        "rm -rf /",
        "rm -rf ~",
        "rm -rf *",
        "rm -r ..",
        "find src -name '*.cs' -delete",
        "find . -delete",
        "mkfs.ext4 /dev/sdb1",
        "dd if=/dev/zero of=/dev/sda",
        "sudo chmod -R 777 /",
        "true && git clean -fd",
        f"git -C {repo} clean -fd",
    ):
        check(f"refused: {command[:56]}", refused(command))

    # ---- tree- and branch-aware ---------------------------------------------------------------------------------
    dirty()
    for command in (
        "git reset --hard",
        "git checkout -- .",
        "git checkout .",
        "git restore .",
        "git restore --worktree .",
    ):
        check(f"refused with uncommitted changes: {command}", refused(command))
    check(
        "a restore of ONE file passes even with changes",
        run("git restore a.txt").returncode == 0,
    )
    check("git stash passes with changes", run("git stash").returncode == 0)
    sh(["git", "stash", "pop", "-q"], repo)
    clean()
    sh(["git", "checkout", "-q", "main"], repo)
    check(
        "git reset --hard on main is refused even when clean",
        refused("git reset --hard"),
    )
    check(
        "a plain push from main is not a force",
        run("git push origin main").returncode == 0,
    )
    check(
        "a force-with-lease from main onto main is refused",
        refused("git push --force-with-lease origin main"),
    )
    sh(["git", "checkout", "-q", "feat"], repo)
    check(
        "a force-with-lease onto another branch than the checked-out one is refused",
        refused("git push --force-with-lease origin other-feat"),
    )

    # ---- the override ------------------------------------------------------------------------------------------
    check(
        "a LEADING override passes",
        run("FLOWOS_DANGER_GUARD_OFF=1 git clean -fd").returncode == 0,
    )
    check(
        "…and is logged",
        "git clean -fd"
        in Path(state, "flowos-danger-guard", "override.log").read_text(),
    )
    check(
        "an override that is not leading does not pass",
        refused("echo x && FLOWOS_DANGER_GUARD_OFF=1 git clean -fd"),
    )
    check(
        "an `env` wrapper does not carry the override",
        refused("env FLOWOS_DANGER_GUARD_OFF=1 git clean -fd"),
    )
    check(
        "the refusal names the safe form", "git clean -n" in run("git clean -fd").stderr
    )

    # ---- fail-open ---------------------------------------------------------------------------------------------
    for label, raw in (
        ("garbage stdin", "not json"),
        ("a non-object payload", "[1]"),
        ("an empty payload", "{}"),
    ):
        r = subprocess.run(
            [sys.executable, str(HOOK)], input=raw, capture_output=True, text=True
        )
        check(f"{label} fails open", r.returncode == 0)
    outside = os.path.join(tmp, "not-a-repo")
    os.makedirs(outside)
    check(
        "outside a git repo the tree-aware rules cannot measure and the command passes",
        run("git reset --hard", cwd=outside).returncode == 0,
    )

    # ---- the instrument can answer «no» ----------------------------------------------------------------------
    spec = importlib.util.spec_from_file_location("danger_guard", HOOK)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    real = module.verdict("git branch -D main", repo, repo)
    module.PROTECTED = ("zz-bogus",)
    bogus = module.verdict("git branch -D main", repo, repo)
    check(
        "with a bogus protected list the same command is NOT caught (the test can fail)",
        real is not None and bogus is None,
    )

print("\nALL PASSED" if not failures else f"\n{len(failures)} FAILED")
sys.exit(1 if failures else 0)
