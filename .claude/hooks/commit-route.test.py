#!/usr/bin/env python3
"""Tests for commit-route.py (flowos-ops#2895, layer 1) — driven as subprocesses against a throwaway git repo (#2545).

What is proven: a row per successful commit command with the route, the kind, the work-context cut and the sign-off
READ FROM THE COMMIT; nothing for a command that is not a commit; a heredoc that merely quotes a commit command is not
a commit; unknown stays unknown (None), never «no»; `--report` counts; and the hook never fails the session.
"""

import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path

HOOK = Path(__file__).with_name("commit-route.py")
failures = []


def check(name, ok):
    print(("  ✓ " if ok else "  ✗ ") + name)
    if not ok:
        failures.append(name)


def git(repo, *args, env=None):
    return subprocess.run(
        ["git", *args],
        cwd=repo,
        capture_output=True,
        text=True,
        env={
            **os.environ,
            "GIT_AUTHOR_NAME": "t",
            "GIT_AUTHOR_EMAIL": "t@example.invalid",
            "GIT_COMMITTER_NAME": "t",
            "GIT_COMMITTER_EMAIL": "t@example.invalid",
            **(env or {}),
        },
    )


def main():
    with tempfile.TemporaryDirectory() as tmp:
        tmp = Path(tmp)
        repo = tmp / "repo"
        repo.mkdir()
        state = tmp / "state"
        ctx_file = tmp / "context.json"
        git(repo, "init", "-q", "-b", "task/x-1")
        git(repo, "config", "commit.gpgsign", "false")

        def write_ctx(issue, branch):
            ctx_file.write_text(
                json.dumps({"issueNumber": issue, "branch": branch}), encoding="utf-8"
            )

        def commit(message, signoff):
            (repo / "f.txt").write_text(message, encoding="utf-8")
            git(repo, "add", "f.txt")
            return git(
                repo, "commit", "-q", *(["-s"] if signoff else []), "-m", message
            )

        def run(command, cwd=None, extra_env=None, args=()):
            env = {
                **os.environ,
                "FLOWOS_COMMIT_ROUTE_DIR": str(state),
                "FLOWOS_CONTEXT_FILE": str(ctx_file),
                **(extra_env or {}),
            }
            return subprocess.run(
                [sys.executable, str(HOOK), *args],
                input=json.dumps(
                    {
                        "tool_input": {"command": command},
                        "cwd": str(cwd or repo),
                        "session_id": "sess-1",
                    }
                ),
                capture_output=True,
                text=True,
                env=env,
            )

        def rows():
            path = state / "log.jsonl"
            return (
                [
                    json.loads(line)
                    for line in path.read_text(encoding="utf-8").splitlines()
                ]
                if path.exists()
                else []
            )

        write_ctx(1, "task/x-1")

        # --- a raw commit, signed off, on the branch the context names
        commit("first", signoff=True)
        r = run('git commit -s -m "first"')
        check(
            "the hook prints nothing and exits 0",
            r.returncode == 0 and r.stdout == "" and r.stderr == "",
        )
        got = rows()[-1] if rows() else {}
        check(
            "a raw signed-off commit on the context's branch: raw / normal / match / signoff true",
            (got.get("route"), got.get("kind"), got.get("ctx"), got.get("signoff"))
            == ("raw", "normal", "match", True),
        )

        # --- sign-off is read from the COMMIT, not from the flags
        commit("second", signoff=False)
        run('git commit -s -m "second"')  # the flag says -s, the commit has no trailer
        check(
            "a command that claims -s but made an unsigned commit is recorded unsigned",
            rows()[-1].get("signoff") is False,
        )

        # --- the flowos route
        commit("third", signoff=True)
        run('flowos commit "third"')
        check("flowos commit is route flowos", rows()[-1].get("route") == "flowos")

        # --- the context cuts
        write_ctx(1, "task/other-2")
        commit("fourth", signoff=True)
        run('git commit -s -m "fourth"')
        check("a context for another branch is stale", rows()[-1].get("ctx") == "stale")
        ctx_file.unlink()
        commit("fifth", signoff=True)
        run('git commit -s -m "fifth"')
        check("no context file is none", rows()[-1].get("ctx") == "none")
        ctx_file.write_text("{not json", encoding="utf-8")
        commit("sixth", signoff=True)
        run('git commit -s -m "sixth"')
        check(
            "an unreadable context file is none, not a crash",
            rows()[-1].get("ctx") == "none",
        )
        write_ctx(1, "task/x-1")

        # --- a second session reads its own context, not the host's (flowos-ops#3484)
        home = tmp / "home"
        data = home / ".local" / "share" / "flowos-ops"
        (data / "session-names").mkdir(parents=True)
        (data / "session-names" / "sess-1.json").write_text(
            json.dumps({"name": "Second"}), encoding="utf-8"
        )
        (data / "context.json").write_text(
            json.dumps({"issueNumber": 9, "branch": "task/other-9"}), encoding="utf-8"
        )
        (data / "context-second.json").write_text(
            json.dumps({"issueNumber": 1, "branch": "task/x-1"}), encoding="utf-8"
        )
        commit("second-session", signoff=True)
        run(
            'git commit -s -m "second-session"',
            extra_env={
                "FLOWOS_CONTEXT_FILE": "",
                "HOME": str(home),
                "XDG_DATA_HOME": "",
            },
        )
        check(
            "without the override the session's own context is read",
            rows()[-1].get("ctx") == "match",
        )

        # --- kinds
        commit("seventh", signoff=True)
        run("git commit --amend -s --no-edit")
        check("--amend is kind amend", rows()[-1].get("kind") == "amend")

        git(repo, "switch", "-q", "-c", "side")
        (repo / "g.txt").write_text("g", encoding="utf-8")
        git(repo, "add", "g.txt")
        git(repo, "commit", "-q", "-s", "-m", "on side")
        git(repo, "switch", "-q", "task/x-1")
        (repo / "h.txt").write_text("h", encoding="utf-8")
        git(repo, "add", "h.txt")
        git(repo, "commit", "-q", "-s", "-m", "on main line")
        git(repo, "merge", "-q", "--no-ff", "-s", "ort", "-m", "merge side", "side")
        run('git commit -m "merge side"')
        check("a merge commit is kind merge", rows()[-1].get("kind") == "merge")

        (repo / ".git" / "rebase-merge").mkdir()
        commit("eighth", signoff=True)
        run('git commit -s -m "eighth"')
        check(
            "a commit during a rebase is kind rebase",
            rows()[-1].get("kind") == "rebase",
        )
        (repo / ".git" / "rebase-merge").rmdir()

        # --- the directory the commit ran in (QA's review of #11038): a `cd` first
        other = tmp / "other"
        other.mkdir()
        git(other, "init", "-q", "-b", "elsewhere")
        git(other, "config", "commit.gpgsign", "false")
        (other / "o.txt").write_text("o", encoding="utf-8")
        git(other, "add", "o.txt")
        git(other, "commit", "-q", "-m", "unsigned in the other repo")  # no -s
        # the main repo's HEAD is signed; the payload cwd is the MAIN repo, the command commits in OTHER
        run(f'cd {other} && git commit -m "unsigned in the other repo"', cwd=repo)
        last = rows()[-1]
        check(
            "cd <other> && git commit with the payload cwd elsewhere: signoff comes from the OTHER repo (unsigned), not HEAD of the cwd",
            last.get("signoff") is False
            and last.get("repo") == "other"
            and last.get("cwd") == "cd",
        )
        check(
            "... and the context cut is read against that repo's branch (stale), not the cwd's",
            last.get("ctx") == "stale",
        )

        run(f'cd "{repo}" && git commit -s -m "back"', cwd=other)
        last = rows()[-1]
        check(
            "a quoted cd back to the first repo: its own sign-off, repo repo",
            last.get("repo") == "repo"
            and last.get("signoff") is True
            and last.get("cwd") == "cd",
        )

        run("cd ../does-not-exist && git commit -s -m x", cwd=repo)
        last = rows()[-1]
        check(
            "a cd that does not resolve: no claim — signoff, ctx and kind are None, cwd unknown",
            last.get("signoff") is None
            and last.get("ctx") is None
            and last.get("kind") is None
            and last.get("cwd") == "unknown",
        )
        run("cd $SOMEWHERE && git commit -s -m x", cwd=repo)
        check(
            "a cd through a variable: unknown too", rows()[-1].get("cwd") == "unknown"
        )

        run('git commit -s -m "plain"')
        check(
            "no cd: the payload cwd is used and the repo is named",
            rows()[-1].get("cwd") == "payload" and rows()[-1].get("repo") == "repo",
        )

        # --- what is NOT a commit
        before = len(rows())
        run("git status")
        run("git log --oneline -3")
        run('echo "git commit -m x"')
        run("git commit-graph write")
        run("ls && flowos commits-list")
        check("commands that are not a commit add no row", len(rows()) == before)

        before = len(rows())
        run("git commit --dry-run -s -m x")
        run("git commit -s --dry-run")
        run("git commit --help")
        run("flowos commit --help")
        check(
            "--dry-run and --help make no commit and add no row", len(rows()) == before
        )

        heredoc = (
            "cat > /tmp/m <<'EOF'\nrun: git commit -m \"quoted in a message\"\nEOF\nls"
        )
        run(heredoc)
        check(
            "a commit command quoted inside a heredoc is text, not a commit",
            len(rows()) == before,
        )

        chained = 'git add -A && git commit -s -m "chained"'
        commit("ninth", signoff=True)
        run(chained)
        check(
            "a commit chained after git add is recorded",
            len(rows()) == before + 1 and rows()[-1].get("route") == "raw",
        )

        run('git -C . commit -s -m "dash C"')
        check(
            "git -C <dir> commit is a raw commit",
            rows()[-1].get("route") == "raw" and len(rows()) == before + 2,
        )

        commit("tenth", signoff=True)
        run('git commit -s -m "docs: explain why --amend is avoided"')
        check(
            "a message that merely mentions --amend is not an amend",
            rows()[-1].get("kind") == "normal",
        )
        commit("eleventh", signoff=True)
        run("git commit -s -F - <<'EOF'\nuse --amend later\nEOF")
        check(
            "--amend inside a heredoc message is not an amend either",
            rows()[-1].get("kind") == "normal",
        )

        # --- unknown is unknown
        r = run('git commit -s -m "elsewhere"', cwd=tmp / "does-not-exist")
        last = rows()[-1]
        check(
            "a cwd that is not a repository: exit 0, signoff None (could not read), not False",
            r.returncode == 0 and last.get("signoff") is None,
        )

        # --- fail-open
        bad = subprocess.run(
            [sys.executable, str(HOOK)],
            input="not json",
            capture_output=True,
            text=True,
            env={**os.environ, "FLOWOS_COMMIT_ROUTE_DIR": str(state)},
        )
        check(
            "garbage on stdin: exit 0, no output",
            bad.returncode == 0 and bad.stdout == "",
        )
        empty = subprocess.run(
            [sys.executable, str(HOOK)],
            input="",
            capture_output=True,
            text=True,
            env={**os.environ, "FLOWOS_COMMIT_ROUTE_DIR": str(state)},
        )
        check("empty stdin: exit 0", empty.returncode == 0)

        # --- the report
        rep = run("", args=("--report",))
        out = rep.stdout
        check(
            "--report prints the totals by route",
            rep.returncode == 0 and "raw git" in out and "flowos" in out,
        )
        check(
            "--report prints the three cuts",
            "raw by kind" in out and "raw by context" in out and "raw sign-off" in out,
        )
        check(
            "--report names what the tool could take over today and later",
            "routable through the tool today" in out,
        )
        check("--report says None means could not read", "None = could not read" in out)

        empty_state = tmp / "empty-state"
        none = subprocess.run(
            [sys.executable, str(HOOK), "--report"],
            capture_output=True,
            text=True,
            env={**os.environ, "FLOWOS_COMMIT_ROUTE_DIR": str(empty_state)},
        )
        check("--report with no rows says so", "no commits recorded" in none.stdout)

        # --- the wrapper and the wiring: the filter lives in the .sh, not in an `if` that recorded nothing live
        def wrapper(command, home):
            env = {**os.environ, "XDG_STATE_HOME": str(home), "TMPDIR": str(home)}
            env.pop("FLOWOS_COMMIT_ROUTE_DIR", None)
            subprocess.run(
                ["bash", str(HOOK.with_suffix(".sh"))],
                input=json.dumps(
                    {"tool_input": {"command": command}, "cwd": str(repo)}
                ),
                capture_output=True,
                text=True,
                env=env,
            )
            return home / "flowos-commit-route" / "log.jsonl"

        check(
            "the wrapper records a chained commit under XDG_STATE_HOME, not TMPDIR",
            wrapper('git add -A && git commit -s -m "w"', tmp / "xdg").exists(),
        )
        check(
            "the wrapper records nothing for a command without a commit",
            not wrapper("git status", tmp / "xdg2").exists(),
        )
        settings = json.loads(
            HOOK.parents[1].joinpath("settings.json").read_text(encoding="utf-8")
        )
        wired = [
            h
            for group in settings["hooks"]["PostToolUse"]
            for h in group["hooks"]
            if "commit-route.sh" in h.get("command", "")
        ]
        check(
            "wired once, with no `if` and not async",
            len(wired) == 1 and "if" not in wired[0] and "async" not in wired[0],
        )

    print(f"{'FAILED' if failures else 'OK'}: {len(failures)} failure(s)")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main())
