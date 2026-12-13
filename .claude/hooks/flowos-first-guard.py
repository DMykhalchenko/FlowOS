#!/usr/bin/env python3
"""PreToolUse guard — enforce the FlowOS "flowos-first" process at the harness level.

Blocks a shell command when it violates the operating procedure and a `flowos`
equivalent exists (AGENTS.md → *Tooling*), printing the correct command to stderr
(exit 2 blocks the tool call and shows the message to the agent; exit 0 allows).

This is the single source of truth: the `.sh` / `.ps1` siblings are thin wrappers
that just forward stdin here, so there is exactly one implementation (no parity
drift). Parsing is done with `shlex`, which tokenises the way the shell does —
respecting quotes and word boundaries — instead of regex-scanning raw text. That
matters because a regex guard is trivially bypassed by wrapping the real command
(`sudo …`, `(git commit --no-verify)`, an unrelated env-assignment prefix) and
trivially false-positives on quoted data (a commit message that merely mentions
`gh pr create`). shlex resolves past any leading assignment either way, so the
same `NAME=value` construct is not treated as suspicious by construction — rule 6
below requires exactly that construct (`GH_TOKEN=… gh pr review`) as the
*correct* form; see that rule's own docstring for why the two don't contradict.

Design choices:
  • Fail-open. A guard must never wedge legitimate work: any parse problem, missing
    field, or unbalanced quoting → exit 0. It errs toward allowing, never toward a
    wrong block. (Consequence: heavily obfuscated violations may slip; acceptable —
    the agent is not adversarial, it just needs guidance on the common case.)
  • No `flowos` CLI, no flowos-first (#12826): in a contributor's clone only the `--no-verify` rule applies.
  • Escape hatch. Prefix a command with `FLOWOS_GUARD_OFF=1` (a real leading env
    assignment, not the token appearing anywhere as data) to override the gh rules —
    for the documented daemon-down fallbacks (AGENTS.md → Daemon unavailable fallback)
    and for a genuinely peer-unavailable self-review (rule 6).
  • `--no-verify` is absolute (AGENTS.md: "Never use --no-verify") — not overridable.
  • flowos-ops exemption is precise: only a `--repo …/flowos-ops` argument exempts
    the *create* rules (that repo legitimately uses raw gh for issue/PR creation).
    A title/body that merely mentions the repo does NOT exempt. The CI-status,
    merge, and review rules are never exempt — see each rule's own comment.

A newline separates sub-commands, and heredoc bodies are removed before tokenising —
both halves of flowos-ops#1323. `cat > f <<'EOF' … EOF` followed by `gh pr merge` used to
tokenise into one run-on argv whose head was `cat`, so EVERY rule in this file silently
failed open behind the most ordinary shape there is (write a long body to a file, then run
the command). Stripping the body without splitting on newlines would still hide the `gh`;
splitting on newlines without stripping the body would falsely block a body that merely
QUOTES a guarded command — a PR body describing this very rule. Both are needed.

One check does not fit the block-and-override shape above: opening a PR (`flowos issue
finish`, `flowos pr open`, or an exempted `gh pr create`) from a branch measurably behind
`origin/main` is not a process violation, so it is not blocked — it is surfaced as a
non-blocking `additionalContext` reminder (`_stale_base_reminder`) and the tool call still
proceeds. See that function's docstring for why it deliberately does not go through check().
"""

import json
import os
import re
import shlex
import shutil
import subprocess
import sys

_ENV_ASSIGN = re.compile(r"[A-Za-z_][A-Za-z0-9_]*=")
_WRAPPERS = {
    "sudo",
    "env",
    "command",
    "nohup",
    "time",
    "builtin",
    "exec",
    "setsid",
    "stdbuf",
}
_OPERATORS = {";", "&", "&&", "|", "||", "(", ")", "<", ">", ">>", "\n"}
_OPERATOR_CHARS = ";&|()<>\n"


def _is_operator(token):
    """True for a token made up entirely of shell operator characters.

    `punctuation_chars` makes shlex emit RUNS of them, so a `;` immediately followed by a
    newline arrives as the single token `";\n"` — which a set-membership test against
    _OPERATORS misses, gluing two commands into one argv.
    """
    return bool(token) and all(ch in _OPERATOR_CHARS for ch in token)


NO_VERIFY = """🚫 --no-verify is forbidden (AGENTS.md → Implementation Lifecycle).
Commit/push gates are NON-BLOCKING by default — the pre-commit hook only runs a fast
gitleaks scan + whitespace format; build/tests run on push via the daemon pipeline.
Just commit/push normally, no bypass needed."""

GUARD_UNPARSEABLE = """🚫 flowos-first-guard could not parse this command, and the raw text
contains a `gh`/`--no-verify` invocation this guard is responsible for gating.
A guard that cannot read its input must not answer "allowed" (flowos-ops#1323): `flowos pr merge`
is the only merge path that gates on CI, so a silent fail-open here is an ungated merge.
Run the guarded command on its own — write any long body to a file in a SEPARATE call — or
override deliberately: FLOWOS_GUARD_OFF=1 <cmd>"""

GH_PR_CREATE = """🚫 Don't run `gh pr create` for FlowOS. Open PRs the flowos-first way:
  • flowos issue finish <N>   → pushes the branch AND opens the PR
  • flowos pr open            → opens a PR for the current work-context branch
  • flowos pr open --pr-repo owner/name  → a FlowOS PR tracking an issue in a
    DIFFERENT repo (e.g. a FlowOS change closing a flowos-ops issue): the work
    context stays on the issue's own repo, --pr-repo says where the PR itself
    opens (flowos-ops#843 — no FLOWOS_GUARD_OFF needed for this case).
flowos-ops PRs are fine with an explicit --repo DMykhalchenko/flowos-ops.
Daemon-down fallback (AGENTS.md): FLOWOS_GUARD_OFF=1 gh pr create --template …"""

GH_ISSUE_CREATE = """🚫 Create FlowOS issues with `flowos issue create` — it builds a governance-compliant
body (type/priority/milestone/parent/trace/DoD) and runs the duplicate-title check.
Raw `gh issue create` is only for the flowos-ops repo (add --repo DMykhalchenko/flowos-ops).
Override for a genuine exception: FLOWOS_GUARD_OFF=1 gh issue create …"""


GH_CI_STATUS = """🚫 Don't read CI status with raw `gh`. Use the flowos-first equivalents:
  • flowos pr checks <N> [--repo owner/name]   → the checks on the PR's HEAD commit, naming that sha
  • flowos pr checks --commit <sha|branch>     → the checks of a COMMIT (a merge on main, a deploy
                                                 status), naming the sha it read (flowos-ops#3020)
  • flowos pipeline status <run-id>            → the steps, and the failing step's captured output

Why this matters: GitHub reports `pending` for a commit with no statuses at all — the same word it
uses for a run in flight — so `gh pr view --json statusCheckRollup` shows the PREVIOUS commit's
green when a follow-up push never triggered CI. `flowos pr checks` says "no check has reported on
<sha>" and exits non-zero (flowos-ops#427).
Override for a genuine exception: FLOWOS_GUARD_OFF=1 gh api …"""


GH_PR_MERGE = """🚫 Don't merge with raw `gh`. Merge the flowos-first way:
  • flowos pr merge <N> [--repo owner/name]

`flowos pr merge` is the only path that checks CI. It refuses a head with no conclusive CI run,
refuses a failed one, and pins the verified head sha so GitHub rejects a merge of a diverged head
(flowos-ops#212/#213/#471). `gh pr merge` asks nothing: FlowOS PR #2351 pushed a new head and merged
it 8 seconds later with no status ever posted on that commit, and main went red.

Not exempt for flowos-ops: `flowos pr merge --repo …` works there too, and that repo has no branch
protection at all (private, free plan), so the daemon gate is its ONLY gate.
Override for a genuine exception: FLOWOS_GUARD_OFF=1 gh pr merge …"""


GH_PR_EDIT_BODY = """🚫 Don't rewrite a PR body with raw `gh`. Use the flowos-first equivalent:
  • flowos pr body <N> --file <path>   (also --stdin, and --repo owner/name)

`gh pr edit` FAILS SILENTLY on this repo. It resolves Projects (classic) as a side effect, that
lookup is deprecated, and the command aborts with a GraphQL error about `projectCards` — something
you never asked about — while the body you did ask to change is left untouched. The error reads
like a warning, so the natural next step is to carry on believing the edit landed (measured twice:
2026-07-18, and again on PR #4706 while filing FlowOS#4707).

`flowos pr body` re-reads the field after writing it, which is the part raw `gh` does not do.
Not exempt for flowos-ops: `flowos pr body --repo …` works there too.
Override for a genuine exception: FLOWOS_GUARD_OFF=1 gh pr edit …"""


GH_PR_EDIT_TITLE = """🚫 Don't rewrite a PR title with raw `gh`. Use the flowos-first equivalent:
  • flowos pr title <N> --file <path>   (also --stdin, and --repo owner/name)

Same failure as the body form: `gh pr edit` aborts on the deprecated Projects (classic) lookup and
changes nothing, reporting an error about `projectCards` rather than about your edit.
`flowos pr title` re-reads the field after the write.
Not exempt for flowos-ops: `flowos pr title --repo …` works there too.
Override for a genuine exception: FLOWOS_GUARD_OFF=1 gh pr edit …"""


GH_PR_REVIEW_SELF = """🚫 A bare `gh pr review` submits as the PR's own author — a silent self-review that
releases auto-merge and prints nothing unusual (observed live on FlowOS#3555, flowos-ops#937/#938).
Use the flowos command: it finds the review credential itself, refuses a review of the PR's own
author, and prints which account it submitted as (flowos-ops#2824, CLI 0.3.74.2139):
  flowos pr review <N> --repo <owner/name> --approve | --comment | --request-changes [--file <path> | --stdin]
Check the identity it will use with `flowos status` (the `review identity` line).
Only on a host whose CLI predates it, the hand form passes the second identity PER COMMAND:
  GH_TOKEN=$(cat ~/.flowos/review-token) gh pr review <N> --repo <owner/name> --approve --body-file <file>

Limitation: this guard can see THAT a token prefix is present, not WHICH account it resolves to — a
prefix pointing at the wrong token still passes; that check would need a network call, the wrong thing
to do inside a PreToolUse hook.
Override for the documented peer-unavailable case: FLOWOS_GUARD_OFF=1 gh pr review …"""


def _has_put_method(rest):
    """True if a `gh api` invocation names PUT — as `-X PUT`, `--method PUT`, or glued `-XPUT`."""
    for i, tok in enumerate(rest):
        if (
            tok in ("-X", "--method")
            and i + 1 < len(rest)
            and rest[i + 1].upper() == "PUT"
        ):
            return True
        if tok.upper() in ("-XPUT", "--METHOD=PUT"):
            return True
    return False


def _is_raw_merge(name, rest):
    """`gh pr merge …`, or its raw-API twin `gh api -X PUT repos/…/pulls/<n>/merge`.

    Both land a merge without consulting the CI gate. `--admin` is not a special case: it is the
    same command with branch protection waived, which is strictly worse.

    The API form must carry PUT. `gh api …/pulls/<n>/merge` with no method is a GET — the read-only
    "is it merged?" probe — and blocking a read would be a false positive.

    `--auto` and `--disable-auto` are NOT merges and are allowed (flowos-ops#1830). They share the
    verb and nothing else: `--disable-auto` cancels a pending auto-merge, and `--auto` ARMS GitHub's
    native auto-merge, which lands the merge later and only once branch protection is satisfied.
    Blocking them was this guard matching the command instead of its effect — and it blocked the
    owner's standing instruction (2026-09-06): "на обеих репах нужно создавать пр с автомерджем".
    A guard that makes the mandated workflow impossible is routed around, and then it guards nothing.

    What this deliberately does NOT claim: that `--auto` is as safe as `flowos pr merge`. It is not —
    it delegates to branch protection, which does not consult the daemon's CI run table, the
    `@flowos hold` marker, or the head-sha pin. That gap is real and is flowos-ops#1830's subject; it
    is a policy question about which gate applies, not something this hook can settle by refusing.
    A BARE `gh pr merge` still lands a merge here and now with nothing consulted at all, and stays
    blocked.
    """
    if name != "gh":
        return False
    if rest[:2] == ["pr", "merge"]:
        return not any(tok in ("--auto", "--disable-auto") for tok in rest)
    if rest[:1] == ["api"] and _has_put_method(rest):
        return any(
            "/pulls/" in tok and tok.rstrip("/").endswith("/merge") for tok in rest
        )
    return False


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
        if tok.lower().startswith("--repo=") and tok.lower().rstrip("/").endswith(
            "/flowos-ops"
        ):
            return True
    return False


_PR_EDIT_BODY_FLAGS = ("--body", "-b", "--body-file", "-F")
_PR_EDIT_TITLE_FLAGS = ("--title", "-t")


def _pr_edit_field(name, rest):
    """Which field a `gh pr edit` is rewriting: "body", "title", or None.

    Deliberately narrow. `gh pr edit` also manages labels, milestones, assignees and reviewers,
    and those have NO flowos equivalent — AGENTS.md explicitly sends label and milestone work to
    raw `gh`. Blocking them would make this guard wrong more often than right, and a guard that
    over-blocks gets switched off, which costs every rule in this file rather than just this one.
    So only the two shapes that DO have an equivalent are refused.

    Body wins when both are present: it is the larger, likelier-to-be-lost payload, and the
    message names the sibling command anyway.
    """
    if name != "gh" or rest[:2] != ["pr", "edit"]:
        return None
    flags = {tok.split("=", 1)[0] for tok in rest}
    if flags & set(_PR_EDIT_BODY_FLAGS):
        return "body"
    if flags & set(_PR_EDIT_TITLE_FLAGS):
        return "title"
    return None


def _is_bare_pr_review(name, rest, has_gh_token_prefix):
    """`gh pr review …` with no `GH_TOKEN=` prefix lands as the PR author (flowos-ops#937/#938).

    Unlike the create/merge/CI-status rules above, a leading env-assignment here is not a
    bypass attempt — it is the REQUIRED form, since the second reviewer identity has to be
    passed per-command (shell state doesn't persist between tool calls). So this rule blocks
    the *absence* of `GH_TOKEN=`, not its presence — the opposite polarity of every other rule
    in this file, which is exactly the contradiction #938 exists to resolve.
    """
    return name == "gh" and rest[:2] == ["pr", "review"] and not has_gh_token_prefix


def _resolve(argv):
    """Resolve argv past leading env-assignments and wrapper words.

    Returns (name, rest, override, has_gh_token_prefix), or (None, None, False, False) for
    an argv that resolves to nothing (e.g. only env-assignments). Shared by check() and
    _stale_base_reminder() so both see the same command past a `FLOWOS_GUARD_OFF=1 …` or
    `sudo …` prefix — before this was factored out, `_stale_base_reminder` looked at the raw
    argv and silently missed a prefixed `flowos issue finish`, which is misleading in the
    other direction from a guard rule: not a bypass (the reminder isn't a violation to bypass),
    just a reminder that quietly didn't fire when it should have.
    """
    if not argv:
        return None, None, False, False
    override = False
    has_gh_token_prefix = False
    i = 0
    while i < len(argv):
        tok = argv[i]
        if _ENV_ASSIGN.match(tok) and "=" in tok:
            if tok == "FLOWOS_GUARD_OFF=1":
                override = True
            if tok.split("=", 1)[0] == "GH_TOKEN":
                has_gh_token_prefix = True
            i += 1
            continue
        if tok in _WRAPPERS:
            i += 1
            continue
        break
    argv = argv[i:]
    if not argv:
        return None, None, override, has_gh_token_prefix
    return argv[0], argv[1:], override, has_gh_token_prefix


def check(argv):
    """Return a guidance message if argv is a process violation, else None."""
    name, rest, override, has_gh_token_prefix = _resolve(argv)
    if name is None:
        return None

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

    # 5. Merging with raw gh → flowos pr merge, the only path that gates on CI (#2354).
    #    NOT exempt for flowos-ops: `flowos pr merge --repo …` works there, and that repo
    #    cannot have branch protection (private on a free plan), so the gate is all it has.
    if _is_raw_merge(name, rest):
        return GH_PR_MERGE

    # 6. Reviewing with no GH_TOKEN= prefix → lands as the PR's own author (flowos-ops#938).
    #    NOT exempt for flowos-ops: a self-review is exactly as silent there.
    #    Note the inverted polarity vs rules 2-5: those block a token PREFIX as a bypass smell;
    #    this one requires it. See _is_bare_pr_review's docstring for why that isn't a contradiction.
    if _is_bare_pr_review(name, rest, has_gh_token_prefix):
        return GH_PR_REVIEW_SELF

    # 7. Rewriting a PR body/title with raw gh → flowos pr body / flowos pr title (FlowOS#4707).
    #    NOT exempt for flowos-ops: both flowos commands take --repo, so the exemption the
    #    create rules get does not apply — same reasoning as rules 4 and 5.
    #    Narrow by design: only the body/title shapes. `gh pr edit --add-label`/`--milestone`
    #    have no equivalent and AGENTS.md sends them to raw `gh` on purpose.
    field = _pr_edit_field(name, rest)
    if field == "body":
        return GH_PR_EDIT_BODY
    if field == "title":
        return GH_PR_EDIT_TITLE

    return None


PR_STALE_BASE_REMIND = """👉 This branch is {n} commit(s) behind main — pull main in before opening the PR:
  git fetch origin main && git merge origin/main   (or rebase, if you prefer linear history)

AGENTS.md → Implementation Lifecycle already says this for the OTHER end of a branch's life
("git switch main && git pull --ff-only BEFORE issue start, every time") — the same reason
applies again here, before handing the branch off as a PR: main has moved since this branch
was cut, and a PR opened against a stale base can pass CI and review on a diff that never
accounted for it, then turn CONFLICTING or get flagged `pr.behind_base` only after the fact
(FlowOS#3541).

This is a reminder, not a block — the PR will still be created."""


def _is_pr_creation(name, rest):
    """`flowos issue finish <N>`, `flowos pr open`, or `gh pr create` (any repo).

    All three actually open a PR, so the stale-base reminder below applies to each — including
    a flowos-ops `gh pr create --repo …/flowos-ops`, which the create-redirect rule (2) above
    exempts from the "use flowos instead" message but which is still, itself, opening a PR.
    """
    if name == "flowos":
        return rest[:2] == ["issue", "finish"] or rest[:2] == ["pr", "open"]
    if name == "gh":
        return rest[:2] == ["pr", "create"]
    return False


def _git(args, timeout=3, cwd=None):
    """Run `git <args>` in `cwd` (None: this process's directory) and return stripped stdout, or
    None on any failure.

    flowos-ops#3225: `cwd` is where the COMMAND runs — the payload's `cwd`, moved by a leading `cd`.
    The hook process runs in the project's main checkout, so a git with no `cwd` measured that
    checkout's branch from a session worktree: «8 behind» about a worktree that was 0 behind.

    Fail-open by construction (AGENTS.md → Evidence: "unknown is not a claim") — a guard that
    cannot measure the branch state (no git, not a repo, no network-fetched `origin/main`,
    detached HEAD) must stay silent, not guess. A 3s timeout keeps a hung `git` from adding
    latency to every PR-creation command this fires on.
    """
    try:
        result = subprocess.run(
            ["git", *args], capture_output=True, text=True, timeout=timeout, cwd=cwd
        )
    except Exception:
        return None
    if result.returncode != 0:
        return None
    return result.stdout.strip()


_HEAD_FLAGS = ("--branch", "--head", "-H")


def _named_head(argv):
    """The head branch a PR-creation command names — `--branch <b>` (`flowos`), `--head <b>` /
    `-H <b>` (`gh`, where `owner:branch` is allowed) — or None when it names none.

    The reminder must measure the PR's head, not the checkout: `flowos pr open --branch <head>` is
    the documented shape for a PR whose head is not the branch the shell stands on (a worktree, a
    cross-repo PR), and counting the checkout there said «27/32 behind» about a head that was 3 behind
    (flowos-ops#3126).
    """
    for i, tok in enumerate(argv):
        for flag in _HEAD_FLAGS:
            if tok == flag and i + 1 < len(argv):
                value = argv[i + 1]
            elif tok.startswith(flag + "=") and flag.startswith("--"):
                value = tok.split("=", 1)[1]
            else:
                continue
            value = value.split(":", 1)[-1].strip()
            return value or None
    return None


def _behind_main_count(head=None, cwd=None):
    """How many commits `origin/main` (falling back to a local `main`) has that the PR's head lacks.

    `head` is the branch the command names (`_named_head`); None means the checked-out branch.
    None back means "could not measure" (no git, detached HEAD, the head already is `main`, a named
    head that exists neither locally nor on `origin`, no `main` ref at all) — never treated as "0
    behind". Prefers `origin/main` since that is what the merge gate actually compares against; falls
    back to a local `main` for a host that has not fetched yet, on the theory that a stale local
    `main` still ancestors true main and so undercounts rather than false-alarms.
    """
    if head:
        if head in ("main", "HEAD"):
            return None
        head_ref = next(
            (
                ref
                for ref in (head, f"origin/{head}")
                if _git(
                    cwd=cwd,
                    args=["rev-parse", "--verify", "--quiet", f"{ref}^{{commit}}"],
                )
                is not None
            ),
            None,
        )
        if head_ref is None:
            return None
    else:
        branch = _git(cwd=cwd, args=["rev-parse", "--abbrev-ref", "HEAD"])
        if not branch or branch in ("main", "HEAD"):
            return None
        head_ref = "HEAD"
    # A count against a main nobody fetched is the count of the last fetch, not of now. A failed fetch
    # (offline, no origin) changes nothing: the count below then reads the refs as they are.
    _git(cwd=cwd, args=["fetch", "--quiet", "origin", "main"], timeout=4)
    for ref in ("origin/main", "main"):
        if _git(cwd=cwd, args=["rev-parse", "--verify", "--quiet", ref]) is None:
            continue
        count = _git(cwd=cwd, args=["rev-list", "--count", f"{head_ref}..{ref}"])
        if count is not None and count.isdigit():
            return int(count)
        return None
    return None


def _command_cwd(subcmds, base):
    """The directory a PR-creation command runs in (flowos-ops#3225): the payload's `cwd`, moved by
    each `cd <dir>` sub-command that comes before it. A `cd` this cannot follow (`cd -`, `cd` with no
    operand, a directory that does not exist) gives None: «could not measure», never the hook's own
    directory, which is the main checkout and the very thing that was measured wrongly.
    """
    here = base
    for argv in subcmds:
        if not argv or argv[0] != "cd":
            continue
        if len(argv) != 2 or argv[1] == "-":
            return None
        target = os.path.expanduser(argv[1])
        if not os.path.isabs(target):
            if not here:
                return None
            target = os.path.join(here, target)
        if not os.path.isdir(target):
            return None
        here = target
    return here


def _stale_base_reminder(subcmds, base_cwd=None):
    """Non-blocking reminder for opening a PR from a branch measurably behind main.

    Unlike every rule in check(), this is advisory, not a process violation, so it does not
    go through check()'s block-and-override channel — it surfaces context and lets the tool
    call proceed (git-add-guard's `permissionDecision: allow` + this hook's own docstring
    philosophy: a guard that over-blocks gets switched off, costing every rule in the file).
    """
    resolved = [_resolve(argv) for argv in subcmds]
    creations = [
        rest
        for name, rest, _override, _token in resolved
        if name is not None and _is_pr_creation(name, rest)
    ]
    if not creations:
        return None
    # The `cd`s count up to the creation command only — one after it does not move where it ran.
    first = next(
        i
        for i, argv in enumerate(subcmds)
        if (r := _resolve(argv))[0] is not None and _is_pr_creation(r[0], r[1])
    )
    cwd = _command_cwd(subcmds[:first], base_cwd)
    if cwd is None and any(argv and argv[0] == "cd" for argv in subcmds[:first]):
        return None
    behind = _behind_main_count(_named_head(creations[0]), cwd)
    if not behind:
        return None
    return PR_STALE_BASE_REMIND.format(n=behind)


def _mask_command_substitutions(command):
    """Replace `$( … )` and `` `…` `` spans with opaque placeholders.

    shlex's punctuation-char tokenizer has no notion of shell command substitution — it
    splits the `(` and `)` inside `$(…)` as bare subshell operators, which shreds the
    documented, CORRECT review-token form `GH_TOKEN=$(cat ~/.flowos/review-token) gh pr
    review …` into unrelated fragments and strips the prefix off the command it belongs
    to (found while adding rule 6's test coverage — the exact form AGENTS.md tells an
    agent to run would otherwise be falsely blocked). Masking first keeps each
    substitution as a single opaque token; callers unmask afterwards.
    """
    placeholders = {}
    out = []
    i, n, counter = 0, len(command), 0
    while i < n:
        ch = command[i]
        if ch == "$" and i + 1 < n and command[i + 1] == "(":
            depth, j = 0, i + 1
            while j < n:
                if command[j] == "(":
                    depth += 1
                elif command[j] == ")":
                    depth -= 1
                    if depth == 0:
                        break
                j += 1
            if j < n:
                key = f"__CMDSUB{counter}__"
                placeholders[key] = command[i : j + 1]
                counter += 1
                out.append(key)
                i = j + 1
                continue
        elif ch == "`":
            j = command.find("`", i + 1)
            if j != -1:
                key = f"__CMDSUB{counter}__"
                placeholders[key] = command[i : j + 1]
                counter += 1
                out.append(key)
                i = j + 1
                continue
        out.append(ch)
        i += 1
    return "".join(out), placeholders


def _unmask(token, placeholders):
    for key, original in placeholders.items():
        if key in token:
            token = token.replace(key, original)
    return token


# A heredoc delimiter is an ordinary shell word: `EOF`, but also `EOF.txt`, `EOF-1`, `PY`.
# Restricting it to [A-Za-z0-9_] truncated the delimiter and then hunted for a terminator
# that never arrives, which turns a benign body into "unterminated" (review finding 4).
_HEREDOC_DELIM = re.compile(
    r"<<-?[ \t]*(?:'([^']*)'|\"([^\"]*)\"|\\?([^\s;&|()<>'\"]+))"
)


def _scan_line_for_heredocs(line, in_single, in_double):
    """Strip `<<DELIM` redirections from one line, quote-aware.

    Returns (cleaned_line, [(delim, allows_leading_tabs), …], in_single, in_double).
    The quote state is carried across lines so a `<<` sitting inside a quoted string —
    prose about redirection, not a redirection — is left alone: consuming lines for a
    delimiter that never terminates would swallow the rest of the command, which is the
    same silent fail-open this whole change exists to remove.

    An unquoted `#` at a word boundary ends the line here, and `shlex.commenters` is turned
    off downstream, because the two cannot both own comments once a newline is a separator:
    shlex drops a comment with `readline()`, which eats the NEWLINE as well and welds the
    next line onto this argv — re-opening this very bug behind `cmd # note` (review finding
    1). Stripping the comment here also keeps a `#`-line's apostrophe or `<<` out of the
    quote/heredoc state, where it corrupted detection in both directions (finding 2).
    """
    out, pending = [], []
    i, n = 0, len(line)
    while i < n:
        ch = line[i]
        if ch == "\\" and not in_single and i + 1 < n:
            out.append(ch)
            out.append(line[i + 1])
            i += 2
            continue
        if (
            ch == "#"
            and not in_single
            and not in_double
            and (i == 0 or line[i - 1] in " \t;&|(")
        ):
            break  # comment — the rest of the line is not command text
        if ch == "'" and not in_double:
            in_single = not in_single
        elif ch == '"' and not in_single:
            in_double = not in_double
        elif ch == "<" and not in_single and not in_double:
            # Consume the WHOLE run of `<` and decide once. Testing only `line[i+2] != "<"`
            # excluded `<<<` at its first character and then advanced a single char, so the
            # loop re-entered at the SECOND `<` — where the remaining `<'…'` reads as a
            # perfectly good heredoc, hunts a terminator that never comes, and refuses a
            # plain `gh api graphql -f query=@- <<<'…'` (found in review of this change).
            run = 0
            while line[i + run : i + run + 1] == "<":
                run += 1
            # `<<` is a heredoc; `<` is a plain redirect and `<<<` a here-STRING.
            if run == 2:
                match = _HEREDOC_DELIM.match(line, i)
                if match:
                    delim = match.group(1) or match.group(2) or match.group(3)
                    pending.append((delim, line[i + 2 : i + 3] == "-"))
                    i = match.end()
                    continue
            out.append(line[i : i + run])
            i += run
            continue
        out.append(ch)
        i += 1
    return "".join(out), pending, in_single, in_double


def strip_heredocs(command):
    """Remove heredoc bodies (and their `<<DELIM` operators) before tokenising.

    A heredoc body is DATA, not commands: tokenising it produced the run-on argv of
    flowos-ops#1323, and splitting it on newlines instead would falsely block a body that
    merely quotes `gh pr merge`. Raises ValueError on an unterminated heredoc — the caller
    turns that into a refusal, not into silence.
    """
    lines = command.split("\n")
    out, i = [], 0
    in_single = in_double = False
    while i < len(lines):
        cleaned, pending, in_single, in_double = _scan_line_for_heredocs(
            lines[i], in_single, in_double
        )
        out.append(cleaned)
        i += 1
        for delim, allows_tabs in pending:
            while True:
                if i >= len(lines):
                    raise ValueError(f"unterminated heredoc <<{delim}")
                body = lines[i]
                i += 1
                # Bash ends a heredoc only on a line matching the delimiter EXACTLY;
                # `EOF ` with a trailing space does NOT terminate it. rstrip()ping ended it
                # early and tokenised the remaining body as commands (review finding 3).
                # Only a CR is tolerated, so a CRLF file behaves like its LF twin.
                candidate = body.rstrip("\r")
                if (candidate.lstrip("\t") if allows_tabs else candidate) == delim:
                    break
    return "\n".join(out)


def split_subcommands(command):
    """Tokenise with shlex and split into sub-commands on shell operators."""
    masked, placeholders = _mask_command_substitutions(strip_heredocs(command))
    lexer = shlex.shlex(masked, posix=True, punctuation_chars=_OPERATOR_CHARS)
    lexer.whitespace_split = True
    # A newline separates commands here; it is not whitespace.
    lexer.whitespace = " \t\r"
    # Comments are already stripped, and shlex would eat the separator along with them.
    lexer.commenters = ""
    subcmds, cur = [], []
    for tok in lexer:  # raises ValueError on unbalanced quotes → caller decides
        if _is_operator(tok):
            if cur:
                subcmds.append(cur)
                cur = []
        else:
            cur.append(_unmask(tok, placeholders))
    if cur:
        subcmds.append(cur)
    return subcmds


_GUARDED_TEXT = re.compile(r"(?:^|[\s;&|(])gh\s+(?:pr|issue|api)\b|--no-verify\b")


def _unparseable_verdict(command):
    """Exit code for a command the tokeniser could not read.

    Fail-open stays the default for anything this guard has no business gating — but not for
    text that carries a guarded verb. `gh pr merge` is the only merge path that does NOT gate
    on CI, so answering "allowed" because the parse failed is indistinguishable from answering
    "allowed" because the command was fine (flowos-ops#1323). The override still applies, so
    nothing wedges.
    """
    # The override covers the `gh` rules only. `--no-verify` is absolute in check() and in
    # this file's docstring, so honouring the override here would make an unbalanced quote
    # the way to bypass the one rule that has none (review finding 5).
    if "--no-verify" not in command and command.lstrip().startswith(
        "FLOWOS_GUARD_OFF=1"
    ):
        return 0
    if _GUARDED_TEXT.search(command):
        sys.stderr.write(GUARD_UNPARSEABLE.strip() + "\n")
        return 2
    return 0


def flowos_cli_absent():
    """True for a contributor's clone: no `flowos` to send them to (#12826), so only the `--no-verify` rule stays.

    A cloud session has no CLI either but keeps every rule (docs/process/cloud-agents.md forbids `gh pr` there), and a host where the tool is
    installed but not on PATH is not a contributor. `FLOWOS_CLI_PRESENT=1|0` in the hook's environment is the test's injection.
    """
    injected = os.environ.get("FLOWOS_CLI_PRESENT", "").strip()
    if injected in ("0", "1"):
        return injected == "0"
    if os.environ.get("CLAUDE_CODE_REMOTE") == "true":
        return False
    tools = os.path.join(os.path.expanduser("~"), ".dotnet", "tools")
    return shutil.which("flowos") is None and shutil.which("flowos", path=tools) is None


def main():
    try:
        payload = json.loads(sys.stdin.read())
        command = (payload.get("tool_input") or {}).get("command") or ""
        base_cwd = payload.get("cwd") or None
    except Exception:
        return 0
    if not command.strip():
        return 0

    if flowos_cli_absent():
        if "--no-verify" not in command:
            return 0
        try:
            if not any(
                "--no-verify" in (check(argv) or "")
                for argv in split_subcommands(command)
            ):
                return 0
        except ValueError:
            pass

    try:
        subcmds = split_subcommands(command)
    except ValueError:
        return _unparseable_verdict(command)

    for argv in subcmds:
        message = check(argv)
        if message:
            sys.stderr.write(message.strip() + "\n")
            return 2

    reminder = _stale_base_reminder(subcmds, base_cwd)
    if reminder:
        sys.stdout.write(
            json.dumps(
                {
                    "hookSpecificOutput": {
                        "hookEventName": "PreToolUse",
                        "permissionDecision": "allow",
                        "additionalContext": reminder,
                    }
                }
            )
        )
    return 0


if __name__ == "__main__":
    sys.exit(main())
