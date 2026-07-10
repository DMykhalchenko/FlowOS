#!/usr/bin/env python3
"""Regression tests for flowos-first-guard.py. Run: python3 flowos-first-guard.test.py

Each case feeds a command through the guard's check() pipeline and asserts whether it
blocks (True) or allows (False). Cases marked `# review:` reproduce a defect found in
the flowos-ops #2238 code review — they must stay green.
"""
import importlib.util
import pathlib
import sys

_spec = importlib.util.spec_from_file_location(
    "flowos_first_guard", pathlib.Path(__file__).with_name("flowos-first-guard.py")
)
guard = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(guard)


def blocks(command):
    """True if the guard would block this command (any sub-command violates)."""
    try:
        subcmds = guard.split_subcommands(command)
    except ValueError:
        return False  # fail-open
    return any(guard.check(argv) for argv in subcmds)


# (command, should_block)
CASES = [
    # --- must BLOCK ---
    ('git commit --no-verify -m "x"', True),
    ("git push --no-verify", True),
    ("gh pr create --title x", True),
    ("gh issue create --title x", True),
    # review false-negatives (leading env / wrapper / subshell / chaining)
    ("GH_TOKEN=$T gh pr create --fill", True),        # review: env-prefix bypass
    ("sudo gh pr create", True),                       # review: sudo bypass
    ("(git commit --no-verify)", True),                # review: subshell bypass
    ("echo hi && gh pr create --title x", True),       # review: chained command
    ("grep -rn FLOWOS_GUARD_OFF=1 . && git commit --no-verify", True),  # review: override-in-data
    # CI status reads have a flowos-first equivalent (flowos pr checks / pipeline status)
    ("gh api repos/DMykhalchenko/FlowOS/commits/abc123/status", True),
    ("gh api repos/Ligare-Method/flowos-ops/commits/abc/status --jq .state", True),  # not exempt for ops
    ("gh pr view 441 --json statusCheckRollup", True),
    ("gh pr view 441 --repo Ligare-Method/flowos-ops --json statusCheckRollup", True),
    # #2354: raw merge bypasses the only CI gate there is (flowos pr merge)
    ("gh pr merge 2351 --squash", True),
    ("gh pr merge --squash --delete-branch", True),
    ("gh pr merge 2351 --admin --squash", True),       # --admin waives protection: strictly worse
    ("gh pr merge 472 --repo Ligare-Method/flowos-ops --squash", True),  # ops is NOT exempt
    ("gh api -X PUT repos/DMykhalchenko/FlowOS/pulls/2351/merge", True),  # raw-API twin
    ("GH_TOKEN=$T gh pr merge 2351", True),            # env-prefix bypass
    ("git push && gh pr merge 2351 --squash", True),   # the exact #2351 shape, chained
    ("gh pr checks 441", True),
    ("FLOWOS_GUARD_OFF=1 gh pr view 441 --json statusCheckRollup", False),
    ("FLOWOS_GUARD_OFF=1 git commit --no-verify", True),  # --no-verify is absolute
    ('gh pr create --title "update flowos-ops docs"', True),  # review: title mention ≠ exemption

    # --- must ALLOW ---
    ('git commit -m "refactor: gh pr create; gh issue create too"', False),  # review: quoted separators
    ('git commit -m "do not use --no-verify ever"', False),   # review: quoted flag as data
    ('gh pr create --repo "Ligare-Method/flowos-ops" --title x', False),  # review: quoted --repo exemption
    ("gh issue create --repo Ligare-Method/flowos-ops -t x", False),
    ("FLOWOS_GUARD_OFF=1 gh pr create --title x", False),      # override
    ("flowos issue finish 2238", False),
    # a PR body/view that isn't a status read must still pass
    ("gh pr view 441 --json body,title", False),
    ("gh api repos/DMykhalchenko/FlowOS/issues/2340", False),
    ("flowos pr checks 441", False),
    ("gh pr view 320", False),
    ("gh issue list --repo DMykhalchenko/FlowOS", False),
    # #2354: the merge rule must not swallow neighbouring verbs or quoted data
    ("FLOWOS_GUARD_OFF=1 gh pr merge 2351 --squash", False),   # documented override
    ("flowos pr merge 472", False),                            # the sanctioned path
    ('git commit -m "revert the gh pr merge that broke main"', False),  # quoted as data
    ("gh pr list --search merge", False),                      # `merge` as a search term
    ("gh api repos/DMykhalchenko/FlowOS/pulls/2351", False),   # reading a PR is not merging it
    ("gh api repos/DMykhalchenko/FlowOS/pulls/2351/merge --method GET", False),  # mergeability probe
    ("gh api graphql -f query='{ viewer { login } }'", False),  # review: read-only graphql allowed
    ("git switch -c feat/cleanup-2024", False),               # review: year-suffixed branch not blocked
    ('git commit -m "fix: thing"', False),
    ("git push -u origin task/foo-2238", False),
]


def run():
    failures = []
    for command, expected in CASES:
        actual = blocks(command)
        mark = "✓" if actual == expected else "✗"
        verb = "BLOCK" if expected else "allow"
        print(f"  {mark} [{verb}] {command}")
        if actual != expected:
            failures.append((command, expected, actual))
    print(f"\n{len(CASES) - len(failures)}/{len(CASES)} passed")
    if failures:
        for command, expected, actual in failures:
            print(f"  FAIL: {command!r} expected block={expected} got {actual}")
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(run())
