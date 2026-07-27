#!/usr/bin/env python3
"""Regression tests for msg-send-guard.py. Run: python3 msg-send-guard.test.py

Two layers:
  (1) unit cases against the decision functions (import), covering the quote-state logic; and
  (2) a SUBPROCESS layer that pipes the real hook JSON to msg-send-guard.py and asserts the exit
      code — the only way to exercise main() and the fail-open guard in `if __name__ == "__main__"`,
      which an import-only suite can never reach (the #2545 shape).
"""
import importlib.util
import json
import pathlib
import subprocess
import sys

_HOOK = pathlib.Path(__file__).with_name("msg-send-guard.py")
_spec = importlib.util.spec_from_file_location("msg_send_guard", _HOOK)
guard = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(guard)


def blocks(command):
    """Mirror main()'s decision at the function level: a recognised prose-carrying command with
    substitution inside double quotes blocks; anything else allows."""
    import shlex
    if command.lstrip().startswith("FLOWOS_GUARD_OFF=1") or "flowos-guard:allow" in command:
        return False
    try:
        tokens = shlex.split(command)
    except ValueError:
        return False
    if guard.guarded_command(tokens) is None:
        return False
    return guard.has_substitution_in_double_quotes(command)


# (command, should_block)
CASES = [
    # --- must BLOCK: backtick or $( inside DOUBLE quotes on a msg send ---
    ('flowos msg send "deploy done `git rev-parse HEAD`"', True),
    ('flowos msg send "status: $(flowos status)"', True),
    ('flowos msg "shorthand with `date` in it"', True),                 # `flowos msg "…"` shorthand
    ('flowos msg send -t ci "ran $(nproc) jobs"', True),                # a flag before the text
    ('flowos msg send "single \'inside\' and `tick`"', True),          # '' are literal inside "" — still dangerous
    ('FLOWOS_SESSION_NAME=zen flowos msg send "x `y`"', True),          # leading env assignment, still a msg send

    # THE Tesseract case: markdown backticks in SINGLE quotes PASS, identical in DOUBLE quotes FAIL.
    ("flowos msg send 'see `CiSteps.Default` and the `format` step'", False),
    ('flowos msg send "see `CiSteps.Default` and the `format` step"', True),

    # --- flowos issue create: the flowos-ops#834 live incident and its prose flags ---
    ('flowos issue create "fix: tap `.fc-card` at INDEX 0"', True),        # backtick in the title
    ('flowos issue create "t" --objective "tap `.fc-trust-label` then wait"', True),  # in --objective
    ('flowos issue create "t" --actual "output was $(git rev-parse HEAD)"', True),    # in --actual
    ("flowos issue create 'fix: tap `.fc-card`' --objective 'safe `sel`'", False),    # single-quoted, safe
    ('flowos issue create "plain title" --priority P2 --type bug', False),            # no substitution

    # --- gh issue/pr create --body ---
    ('gh issue create --repo o/r --body "see `Foo.Bar` above"', True),
    ('gh pr create --title "t" --body "ran $(nproc) jobs"', True),
    ("gh issue create --body 'markdown `code` stays literal in single quotes'", False),
    ("gh pr create --body-file body.md --title \"plain title\"", False),   # file form, no substitution
    ("gh pr view 42", False),                                              # gh, but not a create

    # --- must ALLOW ---
    ('flowos msg send "plain coordination message, no substitution"', False),
    ("flowos msg send 'markdown `code` and $(literal) are safe in single quotes'", False),
    ("flowos msg send --file message.md", False),
    ("flowos msg send --stdin", False),
    ('flowos msg send "escaped \\`tick\\` and \\$(paren) are literal"', False),  # backslash-escaped
    ("FLOWOS_GUARD_OFF=1 flowos msg send \"override $(x)\"", False),    # escape hatch
    ('flowos msg send "allow me" # flowos-guard:allow', False),         # marker
    ('git commit -m "mentions `backticks` but is not msg send"', False),  # not a msg send
    ('echo "a $(b)"', False),                                            # unrelated command
    ("flowos msg watch", False),                                         # msg but not send-with-text
    ("flowos issue get 42", False),                                      # not msg at all
    ('flowos msg send "unbalanced quote', False),                        # unbalanced → fail open
]


def _run_subprocess(command):
    """Drive the real hook as the harness does: JSON on stdin, read the exit code."""
    payload = json.dumps({"tool_input": {"command": command}})
    proc = subprocess.run(
        [sys.executable, str(_HOOK)], input=payload, capture_output=True, text=True
    )
    return proc.returncode


def run():
    failures = []
    for command, expected in CASES:
        actual = blocks(command)
        mark = "✓" if actual == expected else "✗"
        verb = "BLOCK" if expected else "allow"
        print(f"  {mark} [{verb}] {command}")
        if actual != expected:
            failures.append((command, expected, actual))

    # Subprocess layer — exit 2 blocks, exit 0 allows; and malformed stdin must fail open (exit 0).
    print("\n  -- subprocess (main + fail-open) --")
    sub_cases = [
        ('flowos msg send "x `y`"', 2),
        ("flowos msg send 'x `y`'", 0),
        ("flowos msg send --file m.md", 0),
        ('flowos issue create "x `y`"', 2),
        ('gh pr create --body "x $(y)"', 2),
    ]
    for command, expected_code in sub_cases:
        code = _run_subprocess(command)
        mark = "✓" if code == expected_code else "✗"
        print(f"  {mark} exit={code} (want {expected_code})  {command}")
        if code != expected_code:
            failures.append((command, f"exit {expected_code}", f"exit {code}"))

    # Malformed / empty stdin must never wedge a tool call.
    for bad in ["not json at all", "", "{}", '{"tool_input": {}}']:
        proc = subprocess.run([sys.executable, str(_HOOK)], input=bad, capture_output=True, text=True)
        mark = "✓" if proc.returncode == 0 else "✗"
        print(f"  {mark} fail-open exit={proc.returncode}  stdin={bad!r}")
        if proc.returncode != 0:
            failures.append((bad, "exit 0 (fail-open)", f"exit {proc.returncode}"))

    total = len(CASES) + len(sub_cases) + 4
    print(f"\n{total - len(failures)}/{total} passed")
    if failures:
        for command, expected, actual in failures:
            print(f"  FAIL: {command!r} expected {expected} got {actual}")
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(run())
