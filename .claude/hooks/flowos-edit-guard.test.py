#!/usr/bin/env python3
"""Regression tests for flowos-edit-guard.py. Run: python3 flowos-edit-guard.test.py

Each case runs check(file_path, added_content) and asserts whether it blocks. Cases
marked `# fp:` are the false-positive-safe cases from the #2252 DoD.
"""

import importlib.util
import pathlib
import sys

_spec = importlib.util.spec_from_file_location(
    "flowos_edit_guard", pathlib.Path(__file__).with_name("flowos-edit-guard.py")
)
guard = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(guard)


def blocks(file_path, content):
    return guard.check(file_path, content) is not None


# (label, file_path, content, should_block)
CASES = [
    (
        "razor inline style",
        "src/Web/Foo.razor",
        '<div style="color: red">x</div>',
        True,
    ),
    (
        "razor dynamic-ish style",
        "src/Web/Foo.razor",
        '<div style="width: 50%">x</div>',
        True,
    ),
    ("using Moq", "tests/Unit/BarTests.cs", "using Moq;\nusing Xunit;", True),
    ("new Mock<T>", "tests/Unit/BarTests.cs", "var m = new Mock<IThing>();", True),
    (
        "domain generic throw",
        "src/Modules/Booking/Domain/Class.cs",
        'throw new Exception("full");',
        True,
    ),
    (
        "domain ArgumentException",
        "src/Modules/Booking/Domain/Class.cs",
        'throw new ArgumentException("bad");',
        True,
    ),
    ("skip without issue", "tests/Unit/BarTests.cs", '[Fact(Skip="flaky")]', True),
    # review: an unrelated #N/hex elsewhere in the edit must NOT satisfy the ref check
    (
        "skip untracked, hash elsewhere",
        "tests/Unit/BarTests.cs",
        '[Fact(Skip="flaky")]\n// palette #ff0088',
        True,
    ),
    # review: THROW broadened beyond Exception/ArgumentException
    (
        "domain ArgumentNullException",
        "src/Modules/Booking/Domain/Class.cs",
        'throw new ArgumentNullException("x");',
        True,
    ),
    (
        "domain NotSupportedException",
        "src/Modules/Booking/Domain/Class.cs",
        "throw new NotSupportedException();",
        True,
    ),
    # false-positive-safe (must NOT block)
    ("razor class ok", "src/Web/Foo.razor", '<div class="foo">x</div>', False),  # fp
    (
        "razor style no css",
        "src/Web/Foo.razor",
        '<div data-style="x">y</div>',
        False,
    ),  # fp
    # review: PascalCase Blazor component Style="…" param is not an HTML inline style
    (
        "blazor component Style param",
        "src/Web/Foo.razor",
        '<MyComp Style="width:50%" />',
        False,
    ),  # fp
    # review: sanctioned domain error is fine
    (
        "domain InvalidOperationException",
        "src/Modules/Booking/Domain/Class.cs",
        'throw new InvalidOperationException("booking.full");',
        False,
    ),  # fp
    (
        "Moq only in a string",
        "tests/Unit/BarTests.cs",
        'var s = "we do not use Moq";',
        False,
    ),  # fp
    (
        "Moq mentioned in comment",
        "src/App/Svc.cs",
        "// prefer NSubstitute over Moq",
        False,
    ),  # fp
    (
        "generic throw outside domain",
        "src/Modules/Booking/Infrastructure/Repo.cs",
        'throw new Exception("io");',
        False,
    ),  # fp
    (
        "skip with issue ref",
        "tests/Unit/BarTests.cs",
        '[Fact(Skip="blocked by #1234")]',
        False,
    ),  # fp
    (
        "plain domain code",
        "src/Modules/Booking/Domain/Class.cs",
        'throw new InvalidOperationException("booking.class_is_full");',
        False,
    ),
    # --- #4178/#4870: internal ops identifiers must not reach any tracked file -----------
    # Fixture values below are FAKE shapes chosen only to exercise the regexes — never the
    # real staging address or chat ids AGENTS.md -> Internal identifiers refers to by name.
    # A test file is a tracked file too (#4870), so writing a real one here would be the
    # exact bug this suite exists to catch. flowos-guard:allow is the documented escape
    # hatch for a deliberate, fake-shaped fixture value like these.
    (
        "staging host address in a doc",
        "AGENTS.md",
        "`ssh flowos` resolves to `93.184.216.34` on every agent host",  # flowos-guard:allow
        True,
    ),
    (
        "team chat id passed to reply",
        ".claude/agents/flowos-pr-author.md",
        'reply(chat_id="-1009999999999", text="PR Author started")',  # flowos-guard:allow
        True,
    ),
    (
        "owner chat id, unquoted",
        "AGENTS.md",
        'reply(chat_id=987654321, text="x")',  # flowos-guard:allow
        True,
    ),
    (
        "host address in a skill",
        ".claude/skills/verify/SKILL.md",
        "> `93.184.216.34` — recorded as the staging host",  # flowos-guard:allow
        True,
    ),
    # #4870: the rule used to be markdown-scoped, so this exact shape reached HEAD unnoticed
    # inside a .py test fixture. It must now block in any non-binary file, not only .md.
    (
        "staging host address in a .py test fixture",
        ".claude/hooks/some-other-guard.test.py",
        '"`ssh flowos` resolves to `93.184.216.34` on every agent host",',  # flowos-guard:allow
        True,
    ),
    (
        "chat id in a .cs file",
        "src/App/Notify.cs",
        'var payload = $"chat_id=-1009999999999";',  # flowos-guard:allow
        True,
    ),
    # fp: the calibration cases — measured across all 547 tracked .md, these were the only
    # shapes that matched and must not. A four-part version is not an address.
    (
        "fp: RFC1918 LAN lease",
        ".claude/skills/verify/SKILL.md",
        "e.g. 172.20.10.3/28 on wlo1 — READ IT",
        False,
    ),
    (
        "fp: 192.168 LAN address",
        ".claude/skills/verify/SKILL.md",
        "this line used to print `192.168.50.117`",
        False,
    ),
    (
        "fp: loopback",
        "AGENTS.md",
        "check `http://127.0.0.1:5000/` before concluding",
        False,
    ),
    (
        "fp: assembly version",
        "docs/process/dead-code-detection.md",
        "`Microsoft.Build.Framework 15.1.0.0` incompatibility",
        False,
    ),
    (
        "fp: browser UA version",
        "docs/architecture/security.md",
        'curl -A "Mozilla/5.0 (X11; Linux x86_64) Chrome/151.0.0.0" https://x/',
        False,
    ),
    (
        "fp: resolved-at-runtime form",
        ".claude/agents/flowos-pr-author.md",
        'reply(chat_id="<FLOWOS_TEAM_CHAT_ID, read at runtime>", text="x")',
        False,
    ),
    (
        "fp: env-var name only",
        "AGENTS.md",
        "the supergroup `$FLOWOS_TEAM_CHAT_ID` («FlowOS Ops»)",
        False,
    ),
    # #4870: the rule used to be markdown-scoped ("source files have their own reasons to
    # hold an address") — that premise is exactly what let a leak reach HEAD unnoticed in a
    # .py fixture. A .cs file now blocks too, same as .md.
    (
        "a leaked address in a .cs is not exempt",
        "src/App/Svc.cs",
        'var h = "93.184.216.34";',  # flowos-guard:allow
        True,
    ),
    ("normal cs edit", "src/App/Svc.cs", "public int X => 1;", False),
    # --- #6466: Slack team/channel/user ids and bot/app tokens, after the ADR-0002 cutover --
    (
        "slack team id",
        "AGENTS.md",
        "the workspace's team id is `T0C4SBJH8JE`",  # flowos-guard:allow
        True,
    ),
    (
        "slack channel id",
        ".claude/agents/flowos-pr-author.md",
        'Slack__TopicChannels__work = "C0C4W6X7UDA"',  # flowos-guard:allow
        True,
    ),
    (
        "slack user id",
        "AGENTS.md",
        "the owner's member id is `U0C4QGRAVKQ`",  # flowos-guard:allow
        True,
    ),
    (
        "slack channel id in a .cs file",
        "src/App/Notify.cs",
        'var channel = "C0C4W6X7UDA";',  # flowos-guard:allow
        True,
    ),
    (
        "slack bot token",
        "docs/runbooks/slack-setup.md",
        "export SLACK_BOT_TOKEN=xoxb-1234567890-abcdefGHIJKL",  # flowos-guard:allow
        True,
    ),
    (
        "slack app token",
        "docs/runbooks/slack-setup.md",
        "the app-level token is xapp-1-A0C4ABCDEFG-1234567890-abcdef",  # flowos-guard:allow
        True,
    ),
    # fp: the calibration case — 215 matches for the bare [TCU]+9-10-alnum shape across every
    # tracked non-binary file, and every single one was an ordinary all-caps English word with
    # no digit in it. A digit-free match must NOT block, or this rule is unusable in practice.
    (
        "fp: all-caps english word matching the bare shape",
        "AGENTS.md",
        "a merged PR turned `CONFLICTING` for reasons absent from its own diff",
        False,
    ),
    (
        "fp: another all-caps english word matching the bare shape",
        ".github/CODEOWNERS",
        "# CODEOWNERS",
        False,
    ),
    (
        "fp: the config-key NAME, not a value",
        "AGENTS.md",
        "`Slack__TeamId`, `Slack__TopicChannels__<topic>` ... never a literal in a tracked file",
        False,
    ),
]


def _scan_cases():
    """The pre-commit half (--scan) run as a SUBPROCESS — an import-only suite never reaches
    the argv branch in main(), and #2545 is exactly the defect of testing what a hook says
    instead of that anyone hears it."""
    import subprocess
    import tempfile

    guard_path = str(pathlib.Path(__file__).with_name("flowos-edit-guard.py"))
    results = []
    with tempfile.TemporaryDirectory() as d:
        # Fake shapes only (see the header comment on the #4178/#4870 CASES above) — never
        # the real staging address.
        fake_addr = "93.184.216.34"  # flowos-guard:allow
        leak = pathlib.Path(d, "leak.md")
        leak.write_text(f"host `{fake_addr}` here\n", encoding="utf-8")
        clean = pathlib.Path(d, "clean.md")
        clean.write_text("host `$FLOWOS_STAGING_HOST` here\n", encoding="utf-8")
        allowed = pathlib.Path(d, "allowed.md")
        allowed.write_text(
            f"host `{fake_addr}` <!-- flowos-guard:allow -->\n", encoding="utf-8"
        )
        # #4870: the leaked values that caused this issue lived in a .py test fixture,
        # invisible to a .md-only scan. Prove --scan now catches a non-.md file too.
        leak_py = pathlib.Path(d, "leak.test.py")
        leak_py.write_text(f'HOST = "{fake_addr}"\n', encoding="utf-8")

        for label, path, expected in [
            ("--scan blocks a leaked address", leak, 2),
            ("--scan passes the redacted form", clean, 0),
            ("--scan honours flowos-guard:allow", allowed, 0),
            ("--scan blocks a leaked address in a .py file (#4870)", leak_py, 2),
        ]:
            r = subprocess.run(
                [sys.executable, guard_path, "--scan", str(path)],
                capture_output=True,
                text=True,
            )
            results.append((label, r.returncode == expected, r.returncode, expected))
            if expected == 2:
                # the finding must name the file and line, not just fail
                results.append(
                    (
                        label + " names file:line",
                        f"{path}:1" in r.stderr,
                        r.stderr.strip()[:60],
                        "file:line",
                    )
                )
    return results


def _staged_scan_cases():
    """The COMMIT GATE half (--scan-staged) — flowos-ops#1678.

    Run against a throwaway git repo, as a subprocess, because the thing under test is a
    `git diff --cached` call and neither an import-only suite nor a fake index exercises it.

    THE ENVIRONMENT IS SCRUBBED, and that is not tidiness. `git` reads GIT_DIR, GIT_INDEX_FILE
    and GIT_WORK_TREE from the environment, and these tests can be run from inside a hook or a
    git operation that has them set — in which case every `git` call below would silently
    address the REAL repository's index instead of the temp one, and the suite would measure
    something other than what it claims. That failure is invisible: the assertions still pass
    or fail, just about the wrong repo.
    """
    import os
    import subprocess
    import tempfile

    guard_path = str(pathlib.Path(__file__).with_name("flowos-edit-guard.py"))
    results = []

    env = {k: v for k, v in os.environ.items() if not k.startswith("GIT_")}
    env["GIT_CONFIG_GLOBAL"] = os.devnull
    env["GIT_CONFIG_SYSTEM"] = os.devnull

    def git(cwd, *args):
        return subprocess.run(
            ["git", *args], cwd=cwd, env=env, capture_output=True, text=True
        )

    def scan_staged(cwd):
        return subprocess.run(
            [sys.executable, guard_path, "--scan-staged"],
            cwd=cwd,
            env=env,
            capture_output=True,
            text=True,
        )

    # Fake shape only (see the header comment on the #4178/#4870 CASES) — never the real
    # staging address.
    fake_addr = "93.184.216.34"  # flowos-guard:allow

    with tempfile.TemporaryDirectory() as d:
        git(d, "init", "-q")
        git(d, "config", "user.email", "t@example.invalid")
        git(d, "config", "user.name", "t")

        # A tracked file that ALREADY contains a matching sequence on a line nobody will
        # touch — this is the docs/ui/sitemap.html shape that motivated the issue.
        legacy = pathlib.Path(d, "legacy.md")
        legacy.write_text(
            f"pre-existing `{fake_addr}` line\nsecond line\n", encoding="utf-8"
        )
        git(d, "add", "legacy.md")
        # Committed with the guard bypassed — the point is that this content is ALREADY in
        # history, exactly like the minified bundle was.
        git(d, "commit", "-q", "--no-verify", "-m", "seed")

        # THE BUG: editing an unrelated line of that file must now be committable.
        legacy.write_text(
            f"pre-existing `{fake_addr}` line\nsecond line EDITED\n", encoding="utf-8"
        )
        git(d, "add", "legacy.md")
        r = scan_staged(d)
        results.append(
            (
                "--scan-staged allows an edit to an untouched-line file (flowos-ops#1678)",
                r.returncode == 0,
                r.returncode,
                0,
            )
        )
        git(d, "commit", "-q", "--no-verify", "-m", "edit")

        # THE CONTROL Zenbook asked for, and the one that matters most: the guard must still
        # say NO. A commit that genuinely ADDS an identifier to a file that already contains
        # one stays blocked — without this, "the guard stopped nagging" and "the guard stopped
        # working" are the same observation.
        legacy.write_text(
            f"pre-existing `{fake_addr}` line\nsecond line EDITED\nnewly added `{fake_addr}` here\n",
            encoding="utf-8",
        )
        git(d, "add", "legacy.md")
        r = scan_staged(d)
        results.append(
            (
                "--scan-staged STILL BLOCKS a newly added identifier in that same file",
                r.returncode == 2,
                r.returncode,
                2,
            )
        )
        results.append(
            (
                "--scan-staged names the ADDED line, not the pre-existing one",
                "legacy.md:3" in r.stderr and "legacy.md:1" not in r.stderr,
                r.stderr.strip()[:80],
                "legacy.md:3 only",
            )
        )
        git(d, "reset", "-q", "HEAD", "legacy.md")

        # The index is the authority, not the working tree: a line staged CLEAN and then
        # dirtied on disk must not be judged in its newer form. The old whole-file scan read
        # the working tree and got this backwards in both directions.
        drift = pathlib.Path(d, "drift.md")
        drift.write_text("clean `$FLOWOS_STAGING_HOST` line\n", encoding="utf-8")
        git(d, "add", "drift.md")
        drift.write_text(
            f"dirtied `{fake_addr}` line\n", encoding="utf-8"
        )  # NOT staged
        r = scan_staged(d)
        results.append(
            (
                "--scan-staged judges the INDEX, not the working tree",
                r.returncode == 0,
                r.returncode,
                0,
            )
        )

        # And the plain positive: a newly added identifier in a new file is blocked.
        fresh = pathlib.Path(d, "fresh.py")
        fresh.write_text(f'HOST = "{fake_addr}"\n', encoding="utf-8")
        git(d, "add", "fresh.py")
        r = scan_staged(d)
        results.append(
            (
                "--scan-staged blocks a newly added identifier in a new file",
                r.returncode == 2,
                r.returncode,
                2,
            )
        )
    # Its own repo, so the still-staged fresh.py above cannot make this pass for the wrong
    # reason — a marker case that shares an index with a blocking case proves nothing.
    with tempfile.TemporaryDirectory() as d:
        git(d, "init", "-q")
        git(d, "config", "user.email", "t@example.invalid")
        git(d, "config", "user.name", "t")
        marked = pathlib.Path(d, "marked.md")
        marked.write_text(
            f"host `{fake_addr}` <!-- flowos-guard:allow -->\n", encoding="utf-8"
        )
        git(d, "add", "marked.md")
        r = scan_staged(d)
        results.append(
            (
                "--scan-staged honours flowos-guard:allow on an added line",
                r.returncode == 0,
                r.returncode,
                0,
            )
        )

    # A gate that cannot MEASURE must not report clean (AGENTS.md -> Evidence).
    #
    # GIT_CEILING_DIRECTORIES, and it is load-bearing rather than belt-and-braces: this case
    # asserts behaviour in a directory that is NOT a git repository, and whether a temp
    # directory satisfies that depends on where TMPDIR points. Under the pre-commit hook it
    # points INSIDE this repo — scripts/tooling/flowos-local-env.ps1 sets TEMP/TMP to a root
    # under .flowos-tooling/ — so `git diff --cached` found the REAL repo, returned its
    # (clean) staged diff, and the guard exited 0. The case then failed for a reason with
    # nothing to do with the guard, and would have PASSED for the wrong reason had the real
    # index happened to carry a finding. The ceiling stops git's upward search at the temp
    # directory's PARENT, so this measures what it claims wherever it is created. The parent,
    # not the directory itself — measured, not assumed: with the ceiling set to `d`, git still
    # walked above it and found the repo (exit 0); with the parent it stops ("fatal: not a git
    # repository"). A ceiling bounds the walk AT itself, so naming `d` still permits the step
    # out of `d`.
    with tempfile.TemporaryDirectory() as d:
        r = subprocess.run(
            [sys.executable, guard_path, "--scan-staged"],
            cwd=d,
            env=dict(env, GIT_CEILING_DIRECTORIES=os.path.dirname(d)),
            capture_output=True,
            text=True,
        )
        results.append(
            (
                "--scan-staged fails loudly outside a git repo rather than reporting clean",
                r.returncode == 1,
                r.returncode,
                1,
            )
        )

    return results


def run():
    failures = []
    for label, fp, content, expected in CASES:
        actual = blocks(fp, content)
        mark = "✓" if actual == expected else "✗"
        verb = "BLOCK" if expected else "allow"
        print(f"  {mark} [{verb}] {label}")
        if actual != expected:
            failures.append(label)
    total = len(CASES)
    for label, ok, actual, expected in _scan_cases():
        total += 1
        print(f"  {'✓' if ok else '✗'} [scan ] {label}")
        if not ok:
            failures.append(f"{label} (got {actual!r}, want {expected!r})")
    for label, ok, actual, expected in _staged_scan_cases():
        total += 1
        print(f"  {'✓' if ok else '✗'} [stagd] {label}")
        if not ok:
            failures.append(f"{label} (got {actual!r}, want {expected!r})")

    print(f"\n{total - len(failures)}/{total} passed")
    for f in failures:
        print(f"  FAILED: {f}")
    return 1 if failures else 0


# ---------------------------------------------------------------------------------------------------------
# flowos-ops#3060 — a test that is switched off or taken away
# ---------------------------------------------------------------------------------------------------------
import json  # noqa: E402
import os  # noqa: E402
import subprocess  # noqa: E402
import tempfile  # noqa: E402

failures3060 = []


def check3060(name, ok):
    print(("  ✓ " if ok else "  ✗ ") + name)
    if not ok:
        failures3060.append(name)


T = "tests/Unit/BarTests.cs"
# a Skip/Ignore that must be refused
for label, content in (
    ("verbatim Skip without issue", '[Fact(Skip = @"flaky")]'),
    ("interpolated Skip without issue", '[Fact(Skip = $"flaky {x}")]'),
    ("empty Skip reason", '[Fact(Skip = "")]'),
    ("Skip with a constant", "[Fact(Skip = Reasons.Flaky)]"),
    ("Theory Skip with a constant", "[Theory(Skip = Reason)]"),
    ("bare [Ignore]", "[Ignore]"),
    ("[Ignore] with a reason and no issue", '[Ignore("flaky")]'),
):
    check3060(f"refused: {label}", blocks(T, content))
# …and the allow controls
for label, content in (
    ("Skip with an issue", '[Fact(Skip = "flaky, #1234")]'),
    ("verbatim Skip with an issue", '[Fact(Skip = @"blocked by #77")]'),
    ("Ignore with an issue", '[Ignore("blocked by #1234")]'),
    ("a skip removed (nothing added)", "[Fact]"),
    ("a comment that names Skip", "// a [Fact(Skip = Reason)] is refused"),
    ("a doc line that names Ignore", "/// use [Ignore] sparingly"),
    (
        "a plain assignment named Skip (not an attribute)",
        "var o = new Options { Skip = skip };",
    ),
    ("LastSkip is not a Skip", "LastSkip = skip;"),
):
    check3060(f"allowed: {label}", not blocks(T, content))

HOOK = pathlib.Path(__file__).with_name("flowos-edit-guard.py")


with tempfile.TemporaryDirectory() as _root:
    os.makedirs(os.path.join(_root, "tests", "Unit"))

    def gate(command, **env):
        e = {**os.environ, "CLAUDE_PROJECT_DIR": _root, **env}
        if "FLOWOS_GUARD_OFF" not in env:
            e.pop("FLOWOS_GUARD_OFF", None)
        return subprocess.run(
            [sys.executable, str(HOOK), "--bash-gate"],
            input=json.dumps({"cwd": _root, "tool_input": {"command": command}}),
            capture_output=True,
            text=True,
            env=e,
        )

    for command in (
        "rm tests/Unit/BarTests.cs",
        "rm -f tests/Unit/BarTests.cs",
        "rm -rf tests/Unit",
        "git rm tests/Unit/BarTests.cs",
        "git rm --cached tests/Unit/BarTests.cs",
        "git -C . rm tests/Unit/BarTests.cs",
        "mv tests/Unit/BarTests.cs /tmp/BarTests.cs",
        "mv tests/Unit/BarTests.cs tests/Unit/BarTests.cs.bak",
        "git mv tests/Unit/BarTests.cs src/BarTests.cs",
        "mv tests/Unit/BarTests.cs tests/Unit/BarTests.cs.orig",
        "cd tests/Unit && rm BarTests.cs",
        "true && rm tests/Unit/BarTests.cs",
        "sudo rm tests/Unit/BarTests.cs",
        "env X=1 rm tests/Unit/BarTests.cs",
        "timeout 5 rm tests/Unit/BarTests.cs",
        "find tests -name '*Bar*' -delete",
        "find tests/Unit -name '*.cs' -exec rm {} +",
        "rm ./tests/../tests/Unit/BarTests.cs",
    ):
        r = gate(command)
        check3060(
            f"refused: {command[:56]}",
            r.returncode == 2 and "#3060" in r.stderr,
        )
    for command in (
        "rm -rf tests/Unit/bin tests/Unit/obj",
        "rm -rf tests/UI/TestResults",
        "rm src/Foo.cs",
        "rm -rf .tmp/x",
        "mv tests/Unit/BarTests.cs tests/Unit/BazTests.cs",
        "mv tests/Unit/BarTests.cs tests/Integration/BarTests.cs",
        "mv src/Foo.cs tests/Unit/Foo.cs",
        "git mv tests/Unit/BarTests.cs tests/Unit/RenamedTests.cs",
        "cp tests/Unit/BarTests.cs /tmp/x",
        "ls tests/Unit && cat tests/Unit/BarTests.cs",
        "grep -rn Skip tests/ | head",
        "dotnet test tests/Unit",
        "find tests -name '*.cs' -print",
        "echo 'rm tests/Unit/BarTests.cs' > /tmp/note.txt",
        "cat > /tmp/x.md <<'EOF'\nrm tests/Unit/BarTests.cs\nEOF",
    ):
        check3060(f"allowed: {command[:56]}", gate(command).returncode == 0)
    check3060(
        "a marker in the command lets an obsolete test go",
        gate("rm tests/Unit/BarTests.cs  # flowos-guard:allow").returncode == 0,
    )
    check3060(
        "the leading override lets it go",
        gate("FLOWOS_GUARD_OFF=1 rm tests/Unit/BarTests.cs").returncode == 0,
    )
    check3060(
        "an override that is NOT leading does not",
        gate("echo x && FLOWOS_GUARD_OFF=1 rm tests/Unit/BarTests.cs").returncode == 2,
    )
    check3060(
        "garbage stdin fails open",
        subprocess.run(
            [sys.executable, str(HOOK), "--bash-gate"],
            input="not json",
            capture_output=True,
            text=True,
        ).returncode
        == 0,
    )
    check3060(
        "a path built at run time is not seen (stated limit)",
        gate('D=tests/Unit; rm "$D/BarTests.cs"').returncode == 0,
    )

print(
    "\nALL #3060 PASSED" if not failures3060 else f"\n{len(failures3060)} #3060 FAILED"
)


if __name__ == "__main__":
    sys.exit(run() or (1 if failures3060 else 0))
