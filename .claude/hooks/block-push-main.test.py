#!/usr/bin/env python3
"""Tests for block-push-main.py — FlowOS#3040.

The old shell guard passed its own review and let a real push to `flowos-ops` main
through (no PR, no CI, 0 checks on the sha). It had no tests at all, which is the
first finding: a guard nobody exercises is a guard nobody knows the shape of.

Every case below is either the exact command that escaped, or a form close enough
that the next author would reasonably type it.
"""

import importlib.util
import pathlib
import sys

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

print("\nfail-open on a malformed payload")
check("empty command decides nothing", not blocked(""))
check("None command decides nothing", not guard.decide(None, "/tmp", on_main)[0])

print()
if FAILURES:
    print(f"{len(FAILURES)} failing: {', '.join(FAILURES)}")
    sys.exit(1)
print("all passed")
