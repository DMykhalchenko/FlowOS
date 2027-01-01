#!/usr/bin/env python3
"""PreToolUse(Bash) guard — refuse a direct push to a protected branch.

FlowOS#3040. This hook existed and did not stop a real direct push to `flowos-ops`
main (no PR, no CI, 0 status checks on that sha). Two independent defects let it
through, and each is worth stating because each will recur:

1. `git push -u origin HEAD` matched NEITHER check. The refspec check grepped the
   segment for a literal `main`/`master` — `HEAD` is neither, though HEAD *was*
   main. The bare-push check only matched `git push`, `git push origin`, or
   `git push --flag` with NOTHING trailing, so a `-u` flag plus a trailing `HEAD`
   fell between them. `HEAD` is what you type when you do not want to retype the
   branch name: the common shape, not an exotic one.

2. The branch was resolved from `$CLAUDE_PROJECT_DIR` — the SESSION's project —
   rather than the directory the command runs in. In a multi-repo session (FlowOS
   plus flowos-ops as an additional working dir) that judges a push against the
   wrong repository: standing on main in one and a feature branch in the other, the
   guard reads "not protected" and allows it. That is exactly what happened.

GitHub did not catch it either: flowos-ops main has `enforce_admins: false`, so an
admin push bypasses the required check and the remote prints
`Required status check "flowos/ci" is expected` as a WARNING while accepting the
push. Reading that as a rejection is easy and wrong. This hook is therefore the only
real barrier for an admin, which is why it now gets a tested Python core instead of
duplicated shell logic — the pattern flowos-first-guard already established.
"""

import json
import os
import subprocess
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import shell_segments  # noqa: E402

PROTECTED = {"main", "master"}

# `git` options that take their value as the next word, before the subcommand.
_GIT_VALUE_OPTIONS = {"-c", "--git-dir", "--work-tree", "--namespace"}


def _follow(here, target):
    """`target` seen from `here`; None when it is not a directory this can find."""
    target = os.path.expanduser(os.path.expandvars(target))
    if not os.path.isabs(target):
        target = os.path.join(here or "", target)
    return target if os.path.isdir(target) else None


def pushes(command, cwd):
    """(the words after `git push`, the directory it runs in) for every push in `command`.

    Read by `shell_segments`, so a redirect is not an argument, a quoted string is text and each line is a
    command. The directory is the payload's `cwd` moved by each `cd <dir>` before the push, in the same
    subshell or an enclosing one, and by `git -C` (flowos-ops#3505). A move this cannot follow (`cd -`, a
    directory that is not there) leaves the directory as it was.
    """
    moved = {}  # subshell -> directory
    for c in shell_segments.commands(command or ""):
        here = next(
            (
                moved[c.scope[:n]]
                for n in range(len(c.scope), -1, -1)
                if c.scope[:n] in moved
            ),
            cwd,
        )
        if c.verb == "cd":
            target = next((a for a in c.args if a == "-" or not a.startswith("-")), "~")
            moved[c.scope] = (target != "-" and _follow(here, target)) or here
        if c.verb != "git":
            continue
        args = iter(c.args)
        for arg in args:
            if arg == "-C":
                here = _follow(here, next(args, ".")) or here
            elif arg in _GIT_VALUE_OPTIONS:
                next(args, None)
            elif not arg.startswith("-"):
                if arg == "push":
                    yield list(args), here
                break


def push_targets(words):
    """The non-flag words after `git push` — remote and refspecs."""
    return [w for w in words if not w.startswith("-")]


def names_protected_ref(words):
    """An explicit refspec naming a protected branch: `origin main`, `+HEAD:main`, `HEAD:refs/heads/master`."""
    for target in push_targets(words):
        ref = target.lstrip("+").split(":")[-1]
        if ref.removeprefix("refs/heads/") in PROTECTED:
            return True
    return False


def targets_current_branch(words):
    """Whether this push sends the branch we are standing on.

    Covers the bare forms (`git push`, `git push origin`, `git push --force`) AND the
    HEAD forms (`git push -u origin HEAD`, `git push origin HEAD`). The old shell
    version required the command to END after the remote, which is why `-u origin HEAD`
    slipped between its two checks. A `HEAD:main` refspec is caught by
    names_protected_ref before this is consulted.
    """
    targets = push_targets(words)
    if not targets:
        return True  # `git push`, or only flags
    if len(targets) == 1:
        return True  # a remote alone still pushes the current branch
    source = targets[-1].lstrip("+").split(":")[0]
    return source.upper() == "HEAD"


def current_branch(cwd):
    try:
        out = subprocess.run(
            ["git", "rev-parse", "--abbrev-ref", "HEAD"],
            cwd=cwd or ".",
            capture_output=True,
            text=True,
            timeout=5,
        )
        return out.stdout.strip() if out.returncode == 0 else ""
    except Exception:
        return ""


def pushed_branch(words, cwd, branch_lookup):
    """The remote branch this push writes: `origin feat`, `origin HEAD:feat`, or the current branch."""
    targets = push_targets(words)
    if len(targets) >= 2:
        refspec = targets[-1].lstrip("+")
        source, _, destination = refspec.partition(":")
        if destination:
            return destination
        if source.upper() != "HEAD":
            return source
    return branch_lookup(cwd)


def pull_requests(branch, cwd):
    """The PRs whose head is `branch`, as gh reports them; None when that could not be read."""
    try:
        out = subprocess.run(
            [
                "gh",
                "pr",
                "list",
                "--head",
                branch,
                "--state",
                "all",
                "--limit",
                "5",
                "--json",
                "number,state,autoMergeRequest,reviewDecision",
            ],
            cwd=cwd or ".",
            capture_output=True,
            text=True,
            timeout=8,
        )
        return json.loads(out.stdout) if out.returncode == 0 else None
    except Exception:
        return None


def decide_pr_state(
    command, cwd, branch_lookup=current_branch, pr_lookup=pull_requests
):
    """('deny' | 'ask' | '', message) for a push to a branch whose PR has already moved on.

    A PR is armed for auto-merge when it opens and can land minutes after CI goes green, so a
    commit pushed afterwards can be stranded (FlowOS#8511: the half of the definition of done
    pushed after the merge never reached main). A prompt on every push did not look at the PR;
    this does, and asks only where the PR says there is something to lose.
    """
    for words, here in pushes(command, cwd):
        branch = pushed_branch(words, here, branch_lookup)
        if not branch or branch in PROTECTED:
            continue
        prs = pr_lookup(branch, here)
        if not prs:
            continue  # unreadable or no PR yet: a guard that cannot see must not answer "stop"

        opened = [pr for pr in prs if pr.get("state") == "OPEN"]
        if opened:
            # Armed alone is not a risk: every PR is armed at open, and one still waiting for review
            # (or with changes requested) cannot merge before this push re-runs CI. Armed AND approved
            # merges the moment CI is green, so a commit pushed now can land after the merge.
            if (
                opened[0].get("autoMergeRequest")
                and opened[0].get("reviewDecision") == "APPROVED"
            ):
                return "ask", (
                    f"PR #{opened[0]['number']} for '{branch}' is approved and armed for auto-merge: it merges as"
                    " soon as CI is green, and this commit can land after it (FlowOS#8511). `flowos pr checks`"
                    " shows where it stands; `gh pr merge <N> --disable-auto` holds it."
                )
            continue

        merged = [pr for pr in prs if pr.get("state") == "MERGED"]
        if merged:
            return "deny", (
                f"BLOCKED: PR #{merged[0]['number']} for '{branch}' is already merged, so this push would not"
                " reach main (FlowOS#8511). Start the next layer from a fresh main:"
                " `git switch main && git pull --ff-only`, then a new branch and `flowos pr open`."
            )
    return "", ""


def decide(command, cwd, branch_lookup=current_branch):
    """(blocked, message). `branch_lookup` is injectable so tests need no real repo."""
    for words, here in pushes(command, cwd):
        if names_protected_ref(words):
            return True, "BLOCKED: push to protected 'main' is forbidden by FlowOS."

        if targets_current_branch(words):
            branch = branch_lookup(here)
            if branch in PROTECTED:
                return True, (
                    f"BLOCKED: current branch '{branch}' is protected and this push targets it"
                    f" (`git push {' '.join(words)}`). Make a PR instead of a direct push.\n"
                    "Do not read the remote's reply as a refusal: with enforce_admins=false it"
                    " prints 'Required status check is expected' as a WARNING and accepts the"
                    " push anyway (FlowOS#3040)."
                )
    return False, ""


def main():
    try:
        payload = json.loads(sys.stdin.read())
    except Exception:
        return 0  # fail open — a guard must never wedge legitimate work

    command = (payload.get("tool_input") or {}).get("command") or ""

    # #3040 defect 2: resolve the branch from the directory the command actually runs in.
    # The payload's cwd is authoritative; the process cwd is the next best thing.
    # CLAUDE_PROJECT_DIR is deliberately NOT used — in a multi-repo session it names the
    # session's project, which is not necessarily the repo being pushed.
    cwd = payload.get("cwd") or os.getcwd()

    blocked, message = decide(command, cwd)
    if blocked:
        print(message, file=sys.stderr)
        return 2

    verdict, message = decide_pr_state(command, cwd)
    if verdict == "deny":
        print(message, file=sys.stderr)
        return 2
    if verdict == "ask":
        print(
            json.dumps(
                {
                    "hookSpecificOutput": {
                        "hookEventName": "PreToolUse",
                        "permissionDecision": "ask",
                        "permissionDecisionReason": message,
                    }
                }
            )
        )
    return 0


if __name__ == "__main__":
    sys.exit(main())
