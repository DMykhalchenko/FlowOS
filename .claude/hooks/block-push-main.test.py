#!/usr/bin/env python3
"""Tests for block-push-main.py — FlowOS#3040.

The old shell guard passed its own review and let a real push to `flowos-ops` main
through (no PR, no CI, 0 checks on the sha). It had no tests at all, which is the
first finding: a guard nobody exercises is a guard nobody knows the shape of.

Every case below is either the exact command that escaped, or a form close enough
that the next author would reasonably type it.
"""

import importlib.util
import json
import os
import pathlib
import subprocess
import sys
import tempfile

_spec = importlib.util.spec_from_file_location(
    "block_push_main", pathlib.Path(__file__).with_name("block-push-main.py")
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


def on_main(_cwd):
    return "main"


def on_feature(_cwd):
    return "fix/something-123"


def blocked(command, branch_lookup=on_main):
    return guard.decide(command, "/tmp", branch_lookup)[0]


print("the command that actually escaped (#3040)")
# This is verbatim what was run. It matched neither of the old checks: `HEAD` is not
# the literal `main`, and the bare-push branch required the segment to end after the
# remote, which `-u origin HEAD` does not.
check("git push -u origin HEAD on main is blocked", blocked("git push -u origin HEAD"))
check("git push origin HEAD on main is blocked", blocked("git push origin HEAD"))
check("git push -f origin HEAD on main is blocked", blocked("git push -f origin HEAD"))
check(
    "git push --force-with-lease origin HEAD on main is blocked",
    blocked("git push --force-with-lease origin HEAD"),
)

print("\nforms the old guard did catch — must keep working")
check("bare git push on main is blocked", blocked("git push"))
check("git push origin on main is blocked", blocked("git push origin"))
check(
    "explicit origin main is blocked regardless of branch",
    blocked("git push origin main", on_feature),
)
check(
    "HEAD:main refspec is blocked regardless of branch",
    blocked("git push origin HEAD:main", on_feature),
)
check(
    "+HEAD:master force refspec is blocked",
    blocked("git push origin +HEAD:master", on_feature),
)

print("\nmust NOT block legitimate work (a guard that over-blocks gets bypassed)")
check(
    "push of a feature branch is allowed",
    not blocked("git push -u origin HEAD", on_feature),
)
check(
    "push naming a feature branch is allowed",
    not blocked("git push origin fix/thing-1", on_feature),
)
check(
    "pushing a feature branch while standing on main is allowed",
    not blocked("git push origin fix/thing-1"),
)
check(
    "a commit message mentioning the words is not a push",
    not blocked('git commit -m "see git push origin main in the docs"'),
)
check("git status is untouched", not blocked("git status"))

print("\nchained commands: each segment judged on its own")
check(
    "chained push to main is blocked", blocked("git add -A && git push -u origin HEAD")
)
check(
    "chained push of a feature branch is allowed",
    not blocked("git add -A && git push -u origin HEAD", on_feature),
)

print(
    "\n#3040 defect 2: the branch comes from the pushed repo, not the session project"
)
# The old guard read $CLAUDE_PROJECT_DIR, so a push run in flowos-ops was judged
# against FlowOS's branch. Here the lookup receives the cwd it was given, and the
# decision follows THAT repo's branch.
seen = {}


def recording_lookup(cwd):
    seen["cwd"] = cwd
    return "main"


guard.decide("git push -u origin HEAD", "/repos/flowos-ops", recording_lookup)
check(
    "branch is resolved from the command's cwd", seen.get("cwd") == "/repos/flowos-ops"
)

print("\nthe branch's PR (FlowOS#8511): a push after the merge is stranded")
MERGED = [{"number": 8511, "state": "MERGED", "autoMergeRequest": None}]
ARMED = [
    {
        "number": 7,
        "state": "OPEN",
        "autoMergeRequest": {"enabledAt": "x"},
        "reviewDecision": "APPROVED",
    }
]
ARMED_UNREVIEWED = [
    {
        "number": 7,
        "state": "OPEN",
        "autoMergeRequest": {"enabledAt": "x"},
        "reviewDecision": "REVIEW_REQUIRED",
    }
]
ARMED_CHANGES = [
    {
        "number": 7,
        "state": "OPEN",
        "autoMergeRequest": {"enabledAt": "x"},
        "reviewDecision": "CHANGES_REQUESTED",
    }
]
OPEN = [{"number": 7, "state": "OPEN", "autoMergeRequest": None}]
looked_up = []


def prs(result):
    def lookup(branch, _cwd):
        looked_up.append(branch)
        return result

    return lookup


def verdict(command, result, branch_lookup=on_feature):
    return guard.decide_pr_state(command, "/tmp", branch_lookup, prs(result))[0]


check("push to a merged PR's branch is denied", verdict("git push", MERGED) == "deny")
check("push to an armed, approved PR asks", verdict("git push", ARMED) == "ask")
check("armed but awaiting review passes", verdict("git push", ARMED_UNREVIEWED) == "")
check("armed with changes requested passes", verdict("git push", ARMED_CHANGES) == "")
check("push to an open, unarmed PR passes", verdict("git push", OPEN) == "")
check(
    "push to a branch with no PR yet passes",
    verdict("git push -u origin HEAD", []) == "",
)
check("an unreadable PR state fails open", verdict("git push", None) == "")
check(
    "a new PR on a reused branch name wins over the merged one",
    verdict("git push", OPEN + MERGED) == "",
)
check("a non-push is never looked up", verdict("git status", MERGED) == "")

looked_up.clear()
verdict("git push origin fix/other-9", MERGED, on_main)
check("an explicit branch is the one looked up", looked_up == ["fix/other-9"])
looked_up.clear()
verdict("git push origin HEAD:fix/remote-name-3", MERGED)
check(
    "a HEAD:name refspec looks up the remote name", looked_up == ["fix/remote-name-3"]
)
looked_up.clear()
verdict("git push -u origin HEAD", MERGED, on_main)
check("the PR of main is never consulted (decide() owns main)", looked_up == [])


def run_hook(command, gh_output):
    """Subprocess layer: the real main(), with a fake `gh` first on PATH."""
    with tempfile.TemporaryDirectory() as bin_dir:
        gh = os.path.join(bin_dir, "gh")
        with open(gh, "w") as f:
            # Fails unless the fields the decision reads are requested: a fake that prints any JSON
            # whatever it was asked for let a missing reviewDecision pass review (#8545).
            f.write(
                '#!/bin/sh\ncase "$*" in\n*autoMergeRequest*reviewDecision*) ;;\n*) exit 1 ;;\nesac\n'
                "cat <<'EOF'\n" + json.dumps(gh_output) + "\nEOF\n"
            )
        os.chmod(gh, 0o755)
        env = dict(os.environ, PATH=bin_dir + os.pathsep + os.environ["PATH"])
        return subprocess.run(
            [
                sys.executable,
                str(pathlib.Path(__file__).with_name("block-push-main.py")),
            ],
            input=json.dumps({"tool_input": {"command": command}, "cwd": "/tmp"}),
            capture_output=True,
            text=True,
            env=env,
            timeout=20,
        )


done = run_hook("git push origin fix/thing-1", MERGED)
check(
    "main(): merged PR exits 2 with the reason on stderr",
    done.returncode == 2 and "already merged" in done.stderr,
)
done = run_hook("git push origin fix/thing-1", ARMED)
check(
    "main(): armed, approved PR exits 0 and asks through the hook JSON",
    done.returncode == 0
    and json.loads(done.stdout)["hookSpecificOutput"]["permissionDecision"] == "ask",
)
done = run_hook("git push origin fix/thing-1", OPEN)
check("main(): open unarmed PR is silent", done.returncode == 0 and done.stdout == "")

print("\na redirect is not an argument (flowos-ops#3505)")
for tail in (" 2>&1", " >out.log", " > out.log 2>&1", " 2>/dev/null", " &>>out.log"):
    looked_up.clear()
    verdict("git push origin fix/other-9" + tail, MERGED)
    check(f"`{tail.strip()}` leaves the branch", looked_up == ["fix/other-9"])
    check(
        f"origin main{tail} is blocked",
        blocked("git push origin main" + tail, on_feature),
    )

print("\na command on a second line is a command")
check(
    "push to main on a second line is blocked",
    blocked("echo hi\ngit push origin main", on_feature),
)
check(
    "a continued line is one command",
    blocked("git push origin \\\n  main", on_feature),
)
check(
    "a push after a heredoc's opener line is blocked",
    blocked("cat <<EOF > f && git push origin main\nbody\nEOF", on_feature),
)
check(
    "a heredoc body that quotes a push is text",
    not blocked("cat > f <<'EOF'\ngit push origin main\nEOF", on_feature),
)
check(
    "a quoted line that quotes a push is text",
    not blocked('git commit -m "notes\ngit push origin main"', on_feature),
)
check(
    "a comment with an apostrophe hides nothing",
    blocked("# don't\ngit push origin main", on_feature),
)
check(
    "HEAD:refs/heads/main is blocked",
    blocked("git push origin HEAD:refs/heads/main", on_feature),
)

print("\nthe push is judged where the command runs (cd, git -C)")
with tempfile.TemporaryDirectory() as root:
    main_repo, other = os.path.join(root, "on-main"), os.path.join(root, "other")
    os.mkdir(main_repo)
    os.mkdir(other)

    def by_directory(cwd):
        return "main" if os.path.samefile(cwd, main_repo) else "fix/elsewhere-1"

    def judged(command, start):
        return guard.decide(command, start, by_directory)[0]

    check(
        "cd to a feature checkout passes",
        not judged(f"cd {other} && git push", main_repo),
    )
    check("cd to main is blocked", judged(f"cd {main_repo} && git push", other))
    check(
        "a relative cd is followed",
        judged("cd ../on-main\ngit push origin HEAD", other),
    )
    check("git -C to main is blocked", judged(f"git -C {main_repo} push", other))
    check("git -c k=v push is still a push", judged("git -c a=b push", main_repo))
    check(
        "a cd inside a subshell does not outlive it",
        judged(f"(cd {other} && ls); git push", main_repo),
    )
    check(
        "inside the subshell it counts",
        not judged(f"(cd {other} && git push)", main_repo),
    )
    check(
        "a cd that cannot be followed keeps the directory",
        judged("cd /no/such/dir && git push", main_repo),
    )

print("\nfail-open on a malformed payload")
check("empty command decides nothing", not blocked(""))
check("None command decides nothing", not guard.decide(None, "/tmp", on_main)[0])

print()
if FAILURES:
    print(f"{len(FAILURES)} failing: {', '.join(FAILURES)}")
    sys.exit(1)
print("all passed")
