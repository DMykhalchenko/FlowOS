#!/usr/bin/env python3
"""PreToolUse guard — enforce the FlowOS "flowos-first" process at the harness level.

Blocks a shell command when it violates the operating procedure and a `flowos`
equivalent exists (AGENTS.md → *Tooling*), printing the correct command to stderr
(exit 2 blocks the tool call and shows the message to the agent; exit 0 allows).

This is the single source of truth: the `.sh` / `.ps1` siblings are thin wrappers
that just forward stdin here, so there is exactly one implementation (no parity
drift). Parsing is done with `shlex`, which tokenises the way the shell does —
respecting quotes and word boundaries — instead of regex-scanning raw text. That
matters because a regex guard is trivially bypassed (`GH_TOKEN=x gh pr create`,
`sudo …`, `(git commit --no-verify)`) and trivially false-positives on quoted data
(a commit message that merely mentions `gh pr create`).

Design choices:
  • Fail-open. A guard must never wedge legitimate work: any parse problem, missing
    field, or unbalanced quoting → exit 0. It errs toward allowing, never toward a
    wrong block. (Consequence: heavily obfuscated violations may slip; acceptable —
    the agent is not adversarial, it just needs guidance on the common case.)
  • Escape hatch. Prefix a command with `FLOWOS_GUARD_OFF=1` (a real leading env
    assignment, not the token appearing anywhere as data) to override the gh rules —
    for the documented daemon-down fallbacks (AGENTS.md → Daemon unavailable fallback).
  • `--no-verify` is absolute (AGENTS.md: "Never use --no-verify") — not overridable.
  • flowos-ops exemption is precise: only a `--repo …/flowos-ops` argument exempts
    the gh rules (that repo legitimately uses raw gh). A title/body that merely
    mentions the repo does NOT exempt.

Known limitation: sub-commands separated by a bare newline (no `;`/`&&`/`|`) are not
split apart; this only ever under-blocks, never false-blocks.
"""
import json
import re
import shlex
import sys

_ENV_ASSIGN = re.compile(r"[A-Za-z_][A-Za-z0-9_]*=")
_WRAPPERS = {"sudo", "env", "command", "nohup", "time", "builtin", "exec", "setsid", "stdbuf"}
_OPERATORS = {";", "&", "&&", "|", "||", "(", ")", "<", ">", ">>", "\n"}

NO_VERIFY = """🚫 --no-verify is forbidden (AGENTS.md → Implementation Lifecycle).
Commit/push gates are NON-BLOCKING by default — the pre-commit hook only runs a fast
gitleaks scan + whitespace format; build/tests run on push via the daemon pipeline.
Just commit/push normally, no bypass needed."""

GH_PR_CREATE = """🚫 Don't run `gh pr create` for FlowOS. Open PRs the flowos-first way:
  • flowos issue finish <N>   → pushes the branch AND opens the PR
  • flowos pr open            → opens a PR for the current work-context branch
flowos-ops PRs are fine with an explicit --repo Ligare-Method/flowos-ops.
Daemon-down fallback (AGENTS.md): FLOWOS_GUARD_OFF=1 gh pr create --template …"""

GH_ISSUE_CREATE = """🚫 Create FlowOS issues with `flowos issue create` — it builds a governance-compliant
body (type/priority/milestone/parent/trace/DoD) and runs the duplicate-title check.
Raw `gh issue create` is only for the flowos-ops repo (add --repo Ligare-Method/flowos-ops).
Override for a genuine exception: FLOWOS_GUARD_OFF=1 gh issue create …"""


GH_CI_STATUS = """🚫 Don't read CI status with raw `gh`. Use the flowos-first equivalents:
  • flowos pr checks <N> [--repo owner/name]   → the checks on the PR's HEAD commit, naming that sha
  • flowos pipeline status <run-id>            → the steps, and the failing step's captured output

Why this matters: GitHub reports `pending` for a commit with no statuses at all — the same word it
uses for a run in flight — so `gh pr view --json statusCheckRollup` shows the PREVIOUS commit's
green when a follow-up push never triggered CI. `flowos pr checks` says "no check has reported on
<sha>" and exits non-zero (flowos-ops#427).
Override for a genuine exception: FLOWOS_GUARD_OFF=1 gh api …"""


def _is_ci_status_read(name, rest):
    """`gh api …/commits/<sha>/status` or a statusCheckRollup query — both have a flowos equivalent."""
    if name != "gh":
        return False
    if rest[:1] == ["api"]:
        return any("/commits/" in tok and "/status" in tok for tok in rest)
    if rest[:2] == ["pr", "view"]:
        return any("statuscheckrollup" in tok.lower() for tok in rest)
    if rest[:2] == ["pr", "checks"]:
        return True
    return False


def _repo_targets_ops(rest):
    """True only when a --repo/-R argument names the flowos-ops repo."""
    for i, tok in enumerate(rest):
        if tok in ("--repo", "-R") and i + 1 < len(rest):
            if rest[i + 1].lower().endswith("/flowos-ops"):
                return True
        if tok.lower().startswith("--repo=") and tok.lower().rstrip("/").endswith("/flowos-ops"):
            return True
    return False


def check(argv):
    """Return a guidance message if argv is a process violation, else None."""
    if not argv:
        return None

    # Resolve the real command past leading env-assignments and wrapper words.
    override = False
    i = 0
    while i < len(argv):
        tok = argv[i]
        if _ENV_ASSIGN.match(tok) and "=" in tok:
            if tok == "FLOWOS_GUARD_OFF=1":
                override = True
            i += 1
            continue
        if tok in _WRAPPERS:
            i += 1
            continue
        break
    argv = argv[i:]
    if not argv:
        return None

    name, rest = argv[0], argv[1:]

    # 1. --no-verify — absolute, not overridable.
    if name == "git" and "--no-verify" in rest:
        return NO_VERIFY

    if override:
        return None

    targets_ops = _repo_targets_ops(rest)

    # 2. gh pr create → flowos issue finish / flowos pr open.
    if name == "gh" and rest[:2] == ["pr", "create"] and not targets_ops:
        return GH_PR_CREATE

    # 3. gh issue create → flowos issue create.
    if name == "gh" and rest[:2] == ["issue", "create"] and not targets_ops:
        return GH_ISSUE_CREATE

    # 4. Reading CI status with raw gh → flowos pr checks / flowos pipeline status.
    #    NOT exempt for flowos-ops: `flowos pr checks --repo …` works there too.
    if _is_ci_status_read(name, rest):
        return GH_CI_STATUS

    return None


def split_subcommands(command):
    """Tokenise with shlex and split into sub-commands on shell operators."""
    lexer = shlex.shlex(command, posix=True, punctuation_chars=";&|()<>")
    lexer.whitespace_split = True
    subcmds, cur = [], []
    for tok in lexer:  # raises ValueError on unbalanced quotes → caller fails open
        if tok in _OPERATORS:
            if cur:
                subcmds.append(cur)
                cur = []
        else:
            cur.append(tok)
    if cur:
        subcmds.append(cur)
    return subcmds


def main():
    try:
        payload = json.loads(sys.stdin.read())
        command = (payload.get("tool_input") or {}).get("command") or ""
    except Exception:
        return 0
    if not command.strip():
        return 0

    try:
        subcmds = split_subcommands(command)
    except ValueError:
        return 0  # can't parse safely — never block on ambiguity

    for argv in subcmds:
        message = check(argv)
        if message:
            sys.stderr.write(message.strip() + "\n")
            return 2
    return 0


if __name__ == "__main__":
    sys.exit(main())
