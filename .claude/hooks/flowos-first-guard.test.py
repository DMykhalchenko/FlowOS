#!/usr/bin/env python3
"""Regression tests for flowos-first-guard.py. Run: python3 flowos-first-guard.test.py

Two layers:
  (1) unit cases against check()/split_subcommands() (import), covering the per-rule logic; and
  (2) a SUBPROCESS layer (added for flowos-ops#938's rule 6) that pipes the real hook JSON to
      flowos-first-guard.py and asserts the exit code — the only way to exercise main() and the
      fail-open guard in `if __name__ == "__main__"`, which an import-only suite can never reach
      (the #2545 shape).

Cases marked `# review:` reproduce a defect found in the flowos-ops #2238 code review — they
must stay green.
"""

import importlib.util
import json
import os
import pathlib
import subprocess
import sys
import tempfile

_HOOK = pathlib.Path(__file__).with_name("flowos-first-guard.py")
# The CI runner has no `flowos` CLI, where the guard stands down (#12826): every case below states the host it means.
os.environ["FLOWOS_CLI_PRESENT"] = "1"
_spec = importlib.util.spec_from_file_location("flowos_first_guard", _HOOK)
guard = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(guard)


def blocks(command):
    """True if the guard would block this command (any sub-command violates).

    A command the tokeniser cannot read is decided by `_unparseable_verdict`, exactly as
    main() decides it. This helper used to `return False` there — which made every CASES
    entry blind to a parse regression BY CONSTRUCTION: the here-string case sat in the list
    below, went unparseable, and reported "allowed" while the real hook exited 2 (caught in
    review of this change, after 101/101 stayed green through it). A test helper that answers
    a question the hook does not answer is not a weaker test; it is a wrong one.
    """
    try:
        subcmds = guard.split_subcommands(command)
    except ValueError:
        return guard._unparseable_verdict(command) == 2
    return any(guard.check(argv) for argv in subcmds)


# (command, should_block)
CASES = [
    # --- must BLOCK ---
    # FlowOS#4707: `gh pr edit` rewriting a body/title. `gh pr edit` aborts on the deprecated
    # Projects (classic) lookup and leaves the field unchanged, so the flowos commands — which
    # re-read after writing — are the only reliable path.
    ("gh pr edit 4706 --body-file /tmp/b.md", True),
    ("gh pr edit 4706 --body 'text'", True),
    ("gh pr edit 4706 -F /tmp/b.md", True),
    ("gh pr edit 4706 --title 'new title'", True),
    (
        "gh pr edit 4706 --body-file=/tmp/b.md",
        True,
    ),  # `=` form, not just a separate token
    # NOT exempt for flowos-ops, unlike the create rules: `flowos pr body --repo …` works there,
    # so the reason those rules are exempt does not hold here (same as the merge/CI rules).
    ("gh pr edit 9 --repo DMykhalchenko/flowos-ops --body-file /tmp/b.md", True),
    # --- must ALLOW: the load-bearing negatives for #4707 ---
    # These are the cases that decide whether this rule is usable. `gh pr edit` also manages
    # labels, milestones and assignees, which have NO flowos equivalent — AGENTS.md sends that
    # work to raw `gh` deliberately. A guard that blocked them would be wrong more often than
    # right and would get switched off, costing every rule in this file.
    ("gh pr edit 4706 --add-label size:M", False),
    ("gh pr edit 4706 --milestone 'M4 - SaaS Hardening'", False),
    ("gh pr edit 4706 --add-assignee DMykhalchenko", False),
    ("gh pr edit 4706 --add-reviewer flowos-engineering", False),
    # Scope: issues are not in this rule. There is no `flowos issue body` to point at.
    ("gh issue edit 4707 --body-file /tmp/b.md", False),
    ("flowos pr body 4706 --file /tmp/b.md", False),
    ('git commit --no-verify -m "x"', True),
    ("git push --no-verify", True),
    ("gh pr create --title x", True),
    ("gh issue create --title x", True),
    # review false-negatives (leading env / wrapper / subshell / chaining)
    ("GH_TOKEN=$T gh pr create --fill", True),  # review: env-prefix bypass
    ("sudo gh pr create", True),  # review: sudo bypass
    ("(git commit --no-verify)", True),  # review: subshell bypass
    ("echo hi && gh pr create --title x", True),  # review: chained command
    (
        "grep -rn FLOWOS_GUARD_OFF=1 . && git commit --no-verify",
        True,
    ),  # review: override-in-data
    # CI status reads have a flowos-first equivalent (flowos pr checks / pipeline status)
    ("gh api repos/DMykhalchenko/FlowOS/commits/abc123/status", True),
    (
        "gh api repos/DMykhalchenko/flowos-ops/commits/abc/status --jq .state",
        True,
    ),  # not exempt for ops
    ("gh pr view 441 --json statusCheckRollup", True),
    ("gh pr view 441 --repo DMykhalchenko/flowos-ops --json statusCheckRollup", True),
    # #2354: raw merge bypasses the only CI gate there is (flowos pr merge)
    ("gh pr merge 2351 --squash", True),
    ("gh pr merge --squash --delete-branch", True),
    (
        "gh pr merge 2351 --admin --squash",
        True,
    ),  # --admin waives protection: strictly worse
    (
        "gh pr merge 472 --repo DMykhalchenko/flowos-ops --squash",
        True,
    ),  # ops is NOT exempt
    ("gh api -X PUT repos/DMykhalchenko/FlowOS/pulls/2351/merge", True),  # raw-API twin
    ("GH_TOKEN=$T gh pr merge 2351", True),  # env-prefix bypass
    ("git push && gh pr merge 2351 --squash", True),  # the exact #2351 shape, chained
    ("gh pr checks 441", True),
    ("FLOWOS_GUARD_OFF=1 gh pr view 441 --json statusCheckRollup", False),
    ("FLOWOS_GUARD_OFF=1 git commit --no-verify", True),  # --no-verify is absolute
    (
        'gh pr create --title "update flowos-ops docs"',
        True,
    ),  # review: title mention ≠ exemption
    # #938: a bare `gh pr review` submits as the PR's own author
    ("gh pr review 441 --approve", True),
    ('gh pr review 441 --request-changes --body "needs work"', True),
    (
        "gh pr review 441 --repo DMykhalchenko/flowos-ops --approve",
        True,
    ),  # ops is NOT exempt
    ("echo hi && gh pr review 441 --approve", True),  # chained command
    ("sudo gh pr review 441 --approve", True),  # wrapper bypass
    (
        "gh pr review 441 --approve --help",
        True,
    ),  # still bare regardless of trailing flags
    # --- must ALLOW ---
    (
        'git commit -m "refactor: gh pr create; gh issue create too"',
        False,
    ),  # review: quoted separators
    (
        'git commit -m "do not use --no-verify ever"',
        False,
    ),  # review: quoted flag as data
    (
        'gh pr create --repo "DMykhalchenko/flowos-ops" --title x',
        False,
    ),  # review: quoted --repo exemption
    ("gh issue create --repo DMykhalchenko/flowos-ops -t x", False),
    ("FLOWOS_GUARD_OFF=1 gh pr create --title x", False),  # override
    ("flowos issue finish 2238", False),
    # a PR body/view that isn't a status read must still pass
    ("gh pr view 441 --json body,title", False),
    ("gh api repos/DMykhalchenko/FlowOS/issues/2340", False),
    ("flowos pr checks 441", False),
    ("gh pr view 320", False),
    ("gh issue list --repo DMykhalchenko/FlowOS", False),
    # #2354: the merge rule must not swallow neighbouring verbs or quoted data
    # flowos-ops#1830 — `--auto` ARMS GitHub's native auto-merge and `--disable-auto` cancels it.
    # Neither lands a merge, and blocking them made the owner's standing instruction (2026-09-06,
    # "на обеих репах нужно создавать пр с автомерджем") impossible through the sanctioned path.
    ("gh pr merge 5218 --auto --merge", False),
    ("gh pr merge 5218 --repo DMykhalchenko/FlowOS --auto --merge", False),
    ("gh pr merge 5223 --disable-auto", False),
    # The bare form still lands a merge here and now with nothing consulted — still blocked, and
    # pinned next to the exemption so a future widening cannot quietly take it too.
    ("gh pr merge 5218", True),
    ("gh pr merge 5218 --merge", True),
    ("FLOWOS_GUARD_OFF=1 gh pr merge 2351 --squash", False),  # documented override
    ("flowos pr merge 472", False),  # the sanctioned path
    ('git commit -m "revert the gh pr merge that broke main"', False),  # quoted as data
    ("gh pr list --search merge", False),  # `merge` as a search term
    (
        "gh api repos/DMykhalchenko/FlowOS/pulls/2351",
        False,
    ),  # reading a PR is not merging it
    (
        "gh api repos/DMykhalchenko/FlowOS/pulls/2351/merge --method GET",
        False,
    ),  # mergeability probe
    (
        "gh api graphql -f query='{ viewer { login } }'",
        False,
    ),  # review: read-only graphql allowed
    (
        "git switch -c feat/cleanup-2024",
        False,
    ),  # review: year-suffixed branch not blocked
    ('git commit -m "fix: thing"', False),
    ("git push -u origin task/foo-2238", False),
    # #938: the correct, token-prefixed form must pass — the inverted-polarity rule
    ("GH_TOKEN=$(cat ~/.flowos/review-token) gh pr review 441 --approve", False),
    ("GH_TOKEN=$T gh pr review 441 --repo DMykhalchenko/flowos-ops --approve", False),
    ("FLOWOS_GUARD_OFF=1 gh pr review 441 --approve", False),  # documented override
    ("gh pr list --search review", False),  # `review` as a search term, not the verb
    # $(...) command substitution must not shred the token it's inside of
    (
        "GH_TOKEN=`cat ~/.flowos/review-token` gh pr review 441 --approve",
        False,
    ),  # backtick form
    (
        'git commit -m "$(git log -1 --format=%s)"',
        False,
    ),  # $(...) inside an unrelated quoted arg
    # flowos-ops#1323: a heredoc anywhere in the invocation used to suppress EVERY rule —
    # the body tokenised into the same argv, so the guarded verb was never a command head.
    (
        "cat > /tmp/body.md <<'EOF'\nbody text\nEOF\ngh pr merge 2351 --squash",
        True,
    ),
    (
        "cat > /tmp/body.md <<'EOF'\nbody text\nEOF\ngh pr create --title x",
        True,
    ),
    ("cat > /tmp/b <<'EOF'\nx\nEOF\ngh pr checks 4276", True),
    ("cat > /tmp/b <<EOF\nx\nEOF\ngit commit --no-verify", True),  # unquoted delimiter
    ("cat <<-EOF\n\tx\n\tEOF\ngh issue create --title x", True),  # tab-stripping form
    ("echo one\ngh pr merge 5", True),  # a bare newline separates commands
    ("echo one;\ngh pr merge 5", True),  # `;\n` arrives as ONE punctuation token
    # …and the other half: a heredoc BODY is data, so a body quoting a guarded command
    # must NOT be blocked — otherwise writing this issue's own PR body would be refused.
    (
        "cat > /tmp/pr.md <<'EOF'\nNever run gh pr merge by hand; use flowos pr merge.\nEOF",
        False,
    ),
    (
        "cat > /tmp/pr.md <<'EOF'\ngit commit --no-verify is forbidden\nEOF\necho ok",
        False,
    ),
    ("echo 'a << b'\necho done", False),  # `<<` inside quotes is not a heredoc
    ("gh api graphql -f query=@- <<<'{ viewer { login } }'", False),  # here-STRING
]


def _run_subprocess(command):
    """Drive the real hook as the harness does: JSON on stdin, read the exit code."""
    payload = json.dumps({"tool_input": {"command": command}})
    proc = subprocess.run(
        [sys.executable, str(_HOOK)], input=payload, capture_output=True, text=True
    )
    return proc.returncode


def _run_in(cwd, command):
    """Drive the real hook with a chosen cwd, returning (exit_code, stdout)."""
    payload = json.dumps({"tool_input": {"command": command}})
    proc = subprocess.run(
        [sys.executable, str(_HOOK)],
        input=payload,
        capture_output=True,
        text=True,
        cwd=str(cwd),
    )
    return proc.returncode, proc.stdout


def _run_payload_cwd(proc_cwd, payload_cwd, command):
    """flowos-ops#3225: the harness runs the hook in the project's main checkout and names the
    session's directory in the payload's `cwd`. Drive both apart, returning (exit_code, stdout)."""
    payload = {"tool_input": {"command": command}}
    if payload_cwd is not None:
        payload["cwd"] = str(payload_cwd)
    proc = subprocess.run(
        [sys.executable, str(_HOOK)],
        input=json.dumps(payload),
        capture_output=True,
        text=True,
        cwd=str(proc_cwd),
    )
    return proc.returncode, proc.stdout


def _git_repo(tmp_path, ahead_on_main=0):
    """Build a throwaway repo: `main` at a base commit, `task/x` branched off it, then
    `main` advanced by `ahead_on_main` further commits while `task/x` stays put and checked
    out. No `origin` remote, so `_behind_main_count` falls back to the local `main` ref —
    the host-with-no-fetch-yet case its own docstring names.
    """
    tmp_path.mkdir(parents=True, exist_ok=True)

    def run(*a):
        # GIT_DIR/GIT_INDEX_FILE leak in when this runs under a git hook and would point `git` at the
        # real repository instead of the throwaway one (flowos-ops#1679).
        env = {k: v for k, v in os.environ.items() if not k.startswith("GIT_")}
        return subprocess.run(
            ["git", *a],
            cwd=tmp_path,
            check=True,
            capture_output=True,
            text=True,
            env=env,
        )

    run("init", "-q", "-b", "main")
    run("config", "user.email", "test@example.com")
    run("config", "user.name", "Test")
    (tmp_path / "f.txt").write_text("0")
    run("add", "f.txt")
    run("commit", "-q", "-m", "base")
    run("switch", "-q", "-c", "task/x")
    (tmp_path / "f.txt").write_text("task")
    run("commit", "-aq", "-m", "on task branch")
    if ahead_on_main:
        run("switch", "-q", "main")
        for i in range(ahead_on_main):
            (tmp_path / "f.txt").write_text(f"main-{i}")
            run("commit", "-aq", "-m", f"on main {i}")
        run("switch", "-q", "task/x")
    return tmp_path


def _g(path, *a):
    """`git <a>` in `path` with the GIT_* leak scrubbed (see _git_repo)."""
    env = {k: v for k, v in os.environ.items() if not k.startswith("GIT_")}
    return subprocess.run(
        ["git", *a], cwd=path, check=True, capture_output=True, text=True, env=env
    )


def run():
    failures = []
    for command, expected in CASES:
        actual = blocks(command)
        mark = "✓" if actual == expected else "✗"
        verb = "BLOCK" if expected else "allow"
        print(f"  {mark} [{verb}] {command}")
        if actual != expected:
            failures.append((command, expected, actual))

    # Subprocess layer (#938 / #2545) — exit 2 blocks, exit 0 allows.
    print("\n  -- subprocess (main + fail-open) --")
    sub_cases = [
        ("gh pr review 441 --approve", 2),
        ("GH_TOKEN=$(cat ~/.flowos/review-token) gh pr review 441 --approve", 0),
        ("FLOWOS_GUARD_OFF=1 gh pr review 441 --approve", 0),
        ("gh pr merge 2351 --squash", 2),
        ("flowos pr merge 472", 0),
        ('git commit --no-verify -m "x"', 2),
        # flowos-ops#1323, end to end through main(): the heredoc shape blocks…
        ("cat > /tmp/b.md <<'EOF'\nbody\nEOF\ngh pr merge 2351 --squash", 2),
        ("cat > /tmp/b.md <<'EOF'\nbody\nEOF\ngh pr create --title x", 2),
        # …a body that merely quotes the verb does not…
        ("cat > /tmp/b.md <<'EOF'\nnever gh pr merge by hand\nEOF", 0),
        # …and a command the tokeniser cannot read is a REFUSAL, not silence, when the raw
        # text carries a guarded verb — a guard that cannot parse must not answer "allowed".
        ("cat <<'EOF'\nunterminated\ngh pr merge 2351", 2),
        ('echo "unbalanced && gh pr merge 2351', 2),
        # …but only then: an unparseable command with nothing to gate still fails open…
        ("cat <<'EOF'\nunterminated body, no guarded verb", 0),
        ('echo "unbalanced quote', 0),
        # …and the documented override still works, so nothing ever wedges.
        ("FLOWOS_GUARD_OFF=1 cat <<'EOF'\nx\ngh pr merge 2351", 0),
        # --- code-review findings on the #1323 fix itself; each one reproduced through main() ---
        # 1. A `#` comment re-opened the same hole: shlex drops a comment with readline(),
        #    which eats the NEWLINE that had just become the sub-command separator.
        ("cd /tmp # go there\ngh pr merge 2351", 2),
        ("flowos status # health\ngit commit --no-verify -m x", 2),
        ("gh pr merge 2351 # blocked anyway", 2),
        ('echo "hash # inside quotes"\ngh pr merge 2351', 2),  # `#` in quotes is data
        ("echo a#b", 0),  # `#` mid-word is not a comment
        ("cat > f <<'EOF' # trailing note\nbody\nEOF\ngh pr merge 2351", 2),
        # 2. A comment line corrupted quote/heredoc state in BOTH directions.
        # apostrophe: was a false BLOCK
        ("# don't\ncat <<'EOF'\ngh pr merge 2351\nEOF", 0),
        # `<<` in a comment: was a fail-OPEN
        ("# example: cat <<EOF\ngh pr merge 2351\nEOF", 2),
        # 3. Bash ends a heredoc only on an EXACT match — `EOF ` does not terminate it.
        ("cat > /tmp/b <<'EOF'\nEOF \ngh pr merge 2351\nEOF", 0),
        # 4. A delimiter is an ordinary shell word, not just [A-Za-z0-9_].
        ("cat > f <<EOF.txt\ngh pr merge 2351\nEOF.txt", 0),
        ("cat > f <<EOF-1\ngh pr merge 2351\nEOF-1", 0),
        # 5. The override covers the `gh` rules only — `--no-verify` is absolute, and an
        #    unbalanced quote must not become the bypass that rule deliberately lacks.
        ('FLOWOS_GUARD_OFF=1 git commit --no-verify -m "x', 2),
        ('FLOWOS_GUARD_OFF=1 git commit --no-verify -m "x"', 2),
        # control: the gh half still overrides
        ("FLOWOS_GUARD_OFF=1 gh pr merge 2351", 0),
        # control: a `#` inside a stripped body
        ("python3 - <<'PY'\nprint('#')\nPY", 0),
        # A here-string is not a heredoc. The `<<<` exclusion fired only at the FIRST `<` and
        # then advanced one char, so the loop re-entered at the second and read `<'…'` as a
        # fresh heredoc — refusing a plain unguarded read. Subprocess layer, because this
        # fails through the unparseable path, not through any rule.
        ("gh api graphql -f query=@- <<<'{ viewer { login } }'", 0),
        ('grep x <<<"$var"', 0),
        ("cat <<< hello", 0),
        # …and a here-string does not hide a real violation
        ("gh pr merge 2351 <<< x", 2),
        ("cat <<<'a'\ngh pr merge 2351", 2),
        ("a <<<'x' <<'EOF'\nbody\nEOF\ngh pr merge 2351", 2),  # both forms, one line
        ("sort < input.txt\ngh pr merge 2351", 2),  # a single `<` is a plain redirect
    ]
    for command, expected_code in sub_cases:
        code = _run_subprocess(command)
        mark = "✓" if code == expected_code else "✗"
        print(f"  {mark} exit={code} (want {expected_code})  {command}")
        if code != expected_code:
            failures.append((command, f"exit {expected_code}", f"exit {code}"))

    # Malformed / empty stdin must never wedge a tool call (fail-open).
    for bad in ["not json at all", "", "{}", '{"tool_input": {}}']:
        proc = subprocess.run(
            [sys.executable, str(_HOOK)], input=bad, capture_output=True, text=True
        )
        mark = "✓" if proc.returncode == 0 else "✗"
        print(f"  {mark} fail-open exit={proc.returncode}  stdin={bad!r}")
        if proc.returncode != 0:
            failures.append((bad, "exit 0 (fail-open)", f"exit {proc.returncode}"))

    # The CI-status refusal names the command for a COMMIT as well as the one for a PR (flowos-ops#3020).
    msg_cases = []
    proc = subprocess.run(
        [sys.executable, str(_HOOK)],
        input=json.dumps(
            {
                "tool_input": {
                    "command": "gh api repos/DMykhalchenko/FlowOS/commits/abc123/status"
                }
            }
        ),
        capture_output=True,
        text=True,
    )
    msg_cases.append(
        (
            "raw commit-status read → blocked, message names `flowos pr checks --commit`",
            proc.returncode == 2 and "flowos pr checks --commit" in proc.stderr,
        )
    )
    msg_cases.append(
        (
            "…and still names the PR form",
            "flowos pr checks <N>" in proc.stderr,
        )
    )

    # Non-blocking stale-base reminder — real temp repos, real git, exercised through main().
    print("\n  -- stale-base reminder (real git repos) --")
    stale_cases = []
    with tempfile.TemporaryDirectory() as tmp:
        behind = _git_repo(pathlib.Path(tmp) / "behind", ahead_on_main=2)
        code, out = _run_in(behind, "flowos issue finish 42")
        stale_cases.append(
            (
                "flowos issue finish (2 behind) → exit 0, reminder present",
                code == 0
                and '"permissionDecision": "allow"' in out
                and "2 commit(s) behind main" in out,
            )
        )
        code, out = _run_in(behind, "flowos pr open")
        stale_cases.append(
            (
                "flowos pr open (2 behind) → exit 0, reminder present",
                code == 0 and "2 commit(s) behind main" in out,
            )
        )
        code, out = _run_in(
            behind, "gh pr create --repo DMykhalchenko/flowos-ops --fill"
        )
        stale_cases.append(
            (
                "gh pr create --repo …/flowos-ops (2 behind) → reminder still applies",
                code == 0 and "2 commit(s) behind main" in out,
            )
        )
        code, out = _run_in(behind, "git status")
        stale_cases.append(
            (
                "git status (not a PR-creation command) → silent",
                code == 0 and out == "",
            ),
        )
        code, out = _run_in(behind, "FLOWOS_GUARD_OFF=1 flowos issue finish 42")
        stale_cases.append(
            (
                "override prefix still resolves the real command → reminder still fires",
                code == 0 and "2 commit(s) behind main" in out,
            )
        )

        uptodate = _git_repo(pathlib.Path(tmp) / "uptodate", ahead_on_main=0)
        code, out = _run_in(uptodate, "flowos issue finish 42")
        stale_cases.append(
            ("flowos issue finish (up to date) → silent", code == 0 and out == ""),
        )

        # flowos-ops#3126 — the reminder measures the PR's head (`--branch`), not the checkout. `task/x`
        # is 3 behind main and checked out; `fresh` was cut from the latest main (0 behind).
        two = _git_repo(pathlib.Path(tmp) / "two", ahead_on_main=3)
        _g(two, "branch", "fresh", "main")
        code, out = _run_in(two, "flowos pr open --branch fresh")
        stale_cases.append(
            (
                "pr open --branch <fresh head> from a 3-behind checkout → silent (the head is 0 behind)",
                code == 0 and out == "",
            )
        )
        code, out = _run_in(two, "flowos pr open --branch=fresh")
        stale_cases.append(
            ("pr open --branch=<fresh head> → silent", code == 0 and out == "")
        )
        _g(two, "switch", "-q", "fresh")
        code, out = _run_in(two, "flowos pr open --branch task/x")
        stale_cases.append(
            (
                "pr open --branch task/x from an up-to-date checkout → 3 behind, the head's count",
                code == 0 and "3 commit(s) behind main" in out,
            )
        )
        code, out = _run_in(two, "flowos pr open")
        stale_cases.append(
            (
                "pr open (no --branch) on the fresh checkout → silent",
                code == 0 and out == "",
            )
        )
        code, out = _run_in(two, "flowos pr open --branch no-such-branch")
        stale_cases.append(
            (
                "--branch naming no ref → could not measure, silent",
                code == 0 and out == "",
            )
        )
        code, out = _run_in(
            two, "gh pr create --repo DMykhalchenko/flowos-ops --head me:task/x --fill"
        )
        stale_cases.append(
            (
                "gh pr create --head owner:branch → measures that branch",
                code == 0 and "3 commit(s) behind main" in out,
            )
        )

        # flowos-ops#3126 — «after a fetch»: origin/main moves while the clone has not fetched; the count is of
        # the main that exists now, not of the last fetch.
        origin = pathlib.Path(tmp) / "origin.git"
        _g(tmp, "init", "-q", "--bare", "-b", "main", str(origin))
        mine = pathlib.Path(tmp) / "mine"
        _g(tmp, "init", "-q", "-b", "main", str(mine))
        for k, v in (("user.email", "t@example.com"), ("user.name", "T")):
            _g(mine, "config", k, v)
        (mine / "f.txt").write_text("0")
        _g(mine, "add", "f.txt")
        _g(mine, "commit", "-q", "-m", "base")
        _g(mine, "remote", "add", "origin", str(origin))
        _g(mine, "push", "-q", "origin", "main")
        _g(mine, "switch", "-q", "-c", "task/y")
        (mine / "f.txt").write_text("y")
        _g(mine, "commit", "-aq", "-m", "work")
        other = pathlib.Path(tmp) / "other"
        _g(tmp, "clone", "-q", str(origin), str(other))
        for k, v in (("user.email", "t@example.com"), ("user.name", "T")):
            _g(other, "config", k, v)
        for i in range(2):
            (other / "g.txt").write_text(str(i))
            _g(other, "add", "g.txt")
            _g(other, "commit", "-q", "-m", f"main {i}")
        _g(other, "push", "-q", "origin", "main")
        code, out = _run_in(mine, "flowos pr open")
        stale_cases.append(
            (
                "origin/main moved and was never fetched → the reminder fetches, then counts 2",
                code == 0 and "2 commit(s) behind main" in out,
            )
        )

        # flowos-ops#3225 — the hook runs in the main checkout (`behind`, 2 behind); the session's
        # worktree is `uptodate`, level with its main. The payload's cwd is what gets measured.
        code, out = _run_payload_cwd(behind, uptodate, "flowos pr open")
        stale_cases.append(
            (
                "payload cwd level with main, hook's own dir behind → silent (#3225)",
                code == 0 and out == "",
            )
        )
        code, out = _run_payload_cwd(uptodate, behind, "flowos pr open")
        stale_cases.append(
            (
                "payload cwd behind, hook's own dir level → reminder (#3225)",
                code == 0 and "2 commit(s) behind main" in out,
            )
        )
        code, out = _run_payload_cwd(
            uptodate, uptodate, f"cd {behind} && flowos pr open"
        )
        stale_cases.append(
            (
                "a leading cd moves the measured directory → reminder (#3225)",
                code == 0 and "2 commit(s) behind main" in out,
            )
        )
        code, out = _run_payload_cwd(behind, None, "cd behind && flowos pr open")
        stale_cases.append(
            (
                "a relative cd with no payload cwd cannot be followed → silent, not the hook's dir",
                code == 0 and out == "",
            )
        )
        code, out = _run_payload_cwd(uptodate, uptodate, f"flowos pr open; cd {behind}")
        stale_cases.append(
            (
                "a cd AFTER the creation command does not move where it ran → silent",
                code == 0 and out == "",
            )
        )

        # gh pr create for a non-flowos-ops repo is BLOCKED by rule 2 before the reminder is
        # ever reached — the two must not both fire.
        code, out = _run_in(behind, "gh pr create --title x")
        stale_cases.append(
            (
                "gh pr create (non-ops) → blocked by rule 2, no reminder JSON",
                code == 2 and out == "",
            )
        )

    for label, ok in msg_cases + stale_cases:
        mark = "✓" if ok else "✗"
        print(f"  {mark} {label}")
        if not ok:
            failures.append((label, "pass", "fail"))

    total = len(CASES) + len(sub_cases) + 4 + len(msg_cases) + len(stale_cases)
    print(f"\n{total - len(failures)}/{total} passed")
    # #12826: no `flowos` CLI (a contributor's clone) → the gh rules stand down, `--no-verify` does not.
    os.environ["FLOWOS_CLI_PRESENT"] = "0"
    for command, expected_code in [
        ("gh pr create --fill", 0),
        ("gh issue create --title x --body y", 0),
        ("gh pr edit 1 --body x", 0),
        ("echo --no-verify", 0),
        ("git commit --no-verify -m x", 2),
        ("gh pr create --fill && git push --no-verify", 2),
    ]:
        code = _run_subprocess(command)
        mark = "✓" if code == expected_code else "✗"
        print(f"  {mark} no-cli exit={code} (want {expected_code})  {command}")
        if code != expected_code:
            failures.append(
                (command, f"exit {expected_code} without the CLI", f"exit {code}")
            )
    os.environ["FLOWOS_CLI_PRESENT"] = "1"

    if failures:
        for command, expected, actual in failures:
            print(f"  FAIL: {command!r} expected {expected} got {actual}")
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(run())
