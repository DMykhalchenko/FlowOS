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

    print(f"\n{total - len(failures)}/{total} passed")
    for f in failures:
        print(f"  FAILED: {f}")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
