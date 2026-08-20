#!/usr/bin/env python3
"""PreToolUse(Bash|PowerShell) hook — stop `git add p1 p2 ... pN` from silently
dropping valid paths when one pathspec doesn't match anything (#2318).

The failure mode: `git add pathA pathB pathC` where pathA no longer exists (already
`git rm`'d, renamed, typo'd) makes git print `fatal: pathspec 'pathA' did not match
any files` and stage NOTHING — pathB and pathC are silently left unstaged too. The
shell command still "succeeds" from the agent's point of view unless its output is
read carefully, so a `git commit` right after can commit far less than intended with
no visible sign anything went wrong (caught FlowOS#2312 only via a failing CI guard
test, after the PR already merged the wrong diff once).

Fix: when the WHOLE command is a bare `git add` with 2+ plain (non-flag) pathspecs
and no shell chaining, rewrite it to add each path individually. A bad pathspec then
only drops itself — the other paths still stage — and the rewritten command exits
non-zero with a loud marker if anything failed, so the failure can't hide in the
tool output. Left untouched: single-path adds, wildcard forms (`-A`/`.`/`-u`/`-p`),
and anything chained/piped (rewriting inside a chain is unsafe — mirrors
filter-build-output.sh's caution).

Single source of truth; the .sh/.ps1 siblings just forward stdin. Fail-open: any
parse trouble → run the original command unmodified, never block legitimate work.
Escape hatch: FLOWOS_GUARD_OFF=1 as a real leading env assignment skips the rewrite.
"""

import json
import re
import shlex
import sys

_ENV_ASSIGN = re.compile(r"[A-Za-z_][A-Za-z0-9_]*=")
_OPERATORS = {";", "&", "&&", "|", "||", "(", ")", "<", ">", ">>"}
_NON_REWRITABLE_ARGS = {
    ".",
    "-A",
    "--all",
    "-u",
    "--update",
    "-p",
    "--patch",
    "-i",
    "--interactive",
    "-e",
    "--edit",
}


def build_rewrite(paths):
    """Return a shell snippet that adds each path individually, exiting non-zero
    (with a loud marker) if any single path failed to stage."""
    lines = ["_git_add_guard_fail=0"]
    for p in paths:
        q = shlex.quote(p)
        lines.append(
            f'git add -- {q} || {{ echo "GIT-ADD-GUARD: git add failed for: {q}" >&2; _git_add_guard_fail=1; }}'
        )
    lines.append(
        'if [ "$_git_add_guard_fail" = 1 ]; then '
        'echo "GIT-ADD-GUARD: one or more paths failed to stage (see above) — the original '
        "'git add' would have silently committed less than intended. Run 'git status --short' and "
        'reconcile before committing." >&2; exit 1; fi'
    )
    return "\n".join(lines)


def _rewritten_statement(statement):
    """Return a rewritten command string for a single statement (no newlines), or
    None if this statement isn't the risky shape."""
    try:
        lexer = shlex.shlex(statement, posix=True, punctuation_chars=";&|()<>")
        lexer.whitespace_split = True
        tokens = list(lexer)
    except ValueError:
        return None  # unbalanced quoting — never touch, fail open

    if any(tok in _OPERATORS for tok in tokens):
        return None  # chained/piped/redirected — rewriting a sub-part is unsafe, leave alone

    i = 0
    while i < len(tokens) and _ENV_ASSIGN.match(tokens[i]) and "=" in tokens[i]:
        if tokens[i] == "FLOWOS_GUARD_OFF=1":
            return None
        i += 1
    argv = tokens[i:]

    if len(argv) < 4 or argv[0] != "git" or argv[1] != "add":
        return None  # need at least `git add p1 p2`

    paths = argv[2:]
    if any(p.startswith("-") or p in _NON_REWRITABLE_ARGS for p in paths):
        return None  # flags/wildcards present — conservative, don't rewrite
    if len(paths) < 2:
        return None  # single path has no partial-failure risk

    return build_rewrite(paths)


def rewritten_command(command):
    """Return a rewritten command string, or None if nothing in it is the risky shape.

    A multi-line tool call (e.g. `git add a b c` followed on the next line by an
    unrelated command) must never be tokenized as one statement — newline is plain
    shlex whitespace, not a token, so a naive whole-command tokenize silently folds
    the second line's words into the git-add pathspec list (#2572). Each line is
    therefore evaluated independently, and only lines matching the risky shape are
    rewritten; every other line — including the newlines between them — passes
    through untouched.
    """
    if "\n" in command:
        lines = command.split("\n")
        rewritten_lines = [_rewritten_statement(line) for line in lines]
        if not any(r is not None for r in rewritten_lines):
            return None
        return "\n".join(
            r if r is not None else line for r, line in zip(rewritten_lines, lines)
        )

    return _rewritten_statement(command)


def main():
    try:
        payload = json.loads(sys.stdin.read())
        command = (payload.get("tool_input") or {}).get("command") or ""
    except Exception:
        return 0
    if not command.strip():
        return 0

    try:
        new_command = rewritten_command(command)
    except Exception:
        return 0  # a bug in this guard must never block or corrupt a legit command
    if not new_command:
        return 0

    sys.stdout.write(
        json.dumps(
            {
                "hookSpecificOutput": {
                    "hookEventName": "PreToolUse",
                    "permissionDecision": "allow",
                    "updatedInput": {"command": new_command},
                }
            }
        )
    )
    return 0


if __name__ == "__main__":
    sys.exit(main())
