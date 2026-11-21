#!/usr/bin/env python3
"""Tests for grant-redeem.py — driven as a subprocess, with a fake `flowos` that records how it was called (#2545)."""

import json
import os
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

HOOK = Path(__file__).with_name("grant-redeem.py")
HARNESS = Path(__file__).with_name("harness_turn.py")

PHRASE = (
    "grant:secrets:modify:staging/30m/1790000000/7d1f0c9e-0000-4000-8000-000000000001/"
    "AAAAAAAAAAAAAAAAAAAAAA/" + "ab" * 32
)
SESSION = "7d1f0c9e-0000-4000-8000-000000000001"

FAKE = """#!/usr/bin/env bash
# a recording stand-in for `flowos`
dir="$(dirname -- "$0")"
{
  echo "ARGS: $*"
  echo "STDIN: $(cat)"
} >> "$dir/calls.log"
[ -n "$FAKE_SLEEP" ] && sleep "$FAKE_SLEEP"
[ -n "$FAKE_OUT" ] && echo "$FAKE_OUT"
exit "${FAKE_EXIT:-0}"
"""


def run():
    failures = []

    def check(name, cond):
        print(f"  {'✓' if cond else '✗'} {name}")
        if not cond:
            failures.append(name)

    with tempfile.TemporaryDirectory() as tmp:
        bin_dir = os.path.join(tmp, "bin")
        state = os.path.join(tmp, "tmp")
        os.makedirs(bin_dir)
        os.makedirs(state)
        fake = os.path.join(bin_dir, "flowos")
        Path(fake).write_text(FAKE)
        os.chmod(fake, 0o755)
        calls = os.path.join(bin_dir, "calls.log")

        def reset():
            if os.path.exists(calls):
                os.remove(calls)

        def called():
            return Path(calls).read_text() if os.path.exists(calls) else ""

        def hook(payload, with_flowos=True, hook_path=HOOK, **env_extra):
            path = bin_dir + os.pathsep + "/usr/bin" + os.pathsep + "/bin"
            if not with_flowos:
                path = "/usr/bin" + os.pathsep + "/bin"
            env = {**os.environ, "PATH": path, "TMPDIR": state, **env_extra}
            for name in ("FAKE_EXIT", "FAKE_OUT", "FAKE_SLEEP"):
                if name not in env_extra:
                    env.pop(name, None)
            data = payload if isinstance(payload, str) else json.dumps(payload)
            return subprocess.run(
                [sys.executable, str(hook_path)],
                input=data,
                capture_output=True,
                text=True,
                env=env,
            )

        def prompt(text, session=SESSION, **env_extra):
            reset()
            payload = {"prompt": text}
            if session is not None:
                payload["session_id"] = session
            return hook(payload, **env_extra)

        def context(result):
            try:
                out = json.loads(result.stdout)
                return out["hookSpecificOutput"]["additionalContext"]
            except Exception:
                return ""

        # --- a phrase on a line of its own is redeemed for THIS session, through stdin
        r = prompt("please use this\n" + PHRASE + "\nthanks")
        log = called()
        check("exit 0", r.returncode == 0)
        check(
            "redeemed for the session of the payload",
            f"ARGS: grant redeem --session {SESSION}" in log,
        )
        check("the phrase went through stdin", f"STDIN: {PHRASE}" in log)
        check(
            "the phrase is not in any argument",
            all(
                PHRASE not in line
                for line in log.splitlines()
                if line.startswith("ARGS")
            ),
        )
        check("the agent is told it worked", "grant redeem ok" in context(r))
        check("the phrase is never echoed back", PHRASE not in r.stdout)
        check(
            "the answer is hookSpecificOutput for UserPromptSubmit",
            json.loads(r.stdout)["hookSpecificOutput"]["hookEventName"]
            == "UserPromptSubmit",
        )

        r = prompt("   " + PHRASE + "   ")
        check(
            "leading and trailing whitespace is fine", "ARGS: grant redeem" in called()
        )

        # --- a refusal is reported by name, and still never echoes the phrase
        r = prompt(
            PHRASE,
            FAKE_EXIT="1",
            FAKE_OUT="Refused (BadSignature): the signature does not match",
        )
        check("a refusal is said", "grant redeem refused" in context(r))
        check("the refusal names its reason", "BadSignature" in context(r))
        check("exit 0 even when refused: never blocks the prompt", r.returncode == 0)

        r = prompt(PHRASE, FAKE_EXIT="1", FAKE_OUT="Refused: " + PHRASE)
        check(
            "a CLI that echoes the phrase is scrubbed",
            PHRASE not in r.stdout and "[phrase]" in context(r),
        )

        r = prompt(PHRASE, FAKE_EXIT="0", FAKE_OUT="x" * 2000)
        check("long output is cut", len(context(r)) < 800)

        # --- what is NOT a phrase
        for name, text in (
            ("a mention in a sentence", "here it is: " + PHRASE),
            ("a quoted line", "`" + PHRASE + "`"),
            ("a fenced line", "```\n> " + PHRASE + "\n```"),
            ("a prompt with no phrase", "fix the failing test please"),
            ("an empty prompt", ""),
        ):
            r = prompt(text)
            check(f"{name}: nothing redeemed", called() == "")
            check(f"{name}: nothing printed", r.stdout == "")

        # --- a prompt that wears the harness wrapper is never the owner's
        for marker in ("<task-notification>", "SYSTEM NOTIFICATION", "<event>"):
            r = prompt(f"{marker} something\n{PHRASE}\n")
            check(f"marker {marker!r}: nothing redeemed", called() == "")
            check(f"marker {marker!r}: nothing printed", r.stdout == "")

        # the shared list cannot be loaded → unknown is not a yes
        alone = os.path.join(tmp, "alone")
        os.makedirs(alone)
        shutil.copy(HOOK, os.path.join(alone, "grant-redeem.py"))
        reset()
        r = hook(
            {"prompt": PHRASE, "session_id": SESSION},
            hook_path=os.path.join(alone, "grant-redeem.py"),
        )
        check(
            "without harness_turn.py nothing is redeemed (refused by default)",
            called() == "" and r.stdout == "",
        )
        check("harness_turn.py exists next to the hook", HARNESS.exists())

        # --- no session, no redemption
        for session in (None, "", "   "):
            r = prompt(PHRASE, session=session)
            check(f"session {session!r}: nothing redeemed", called() == "")

        # --- at most three lines
        many = "\n".join(PHRASE.replace("AAAA", f"{i:04d}") for i in range(6))
        r = prompt(many)
        check(
            "six pasted phrases make three calls",
            called().count("ARGS: grant redeem") == 3,
        )

        # --- revoke
        r = prompt("grant:revoke")
        check(
            "grant:revoke ends this session's grants",
            f"ARGS: grant revoke --session {SESSION}" in called(),
        )
        check("revoke is said", "grant revoke ok" in context(r))
        r = prompt("please grant:revoke")
        check("a mention of revoke does nothing", called() == "")

        # --- fail-open: it never blocks and says what did not happen
        reset()
        r = hook({"prompt": PHRASE, "session_id": SESSION}, with_flowos=False)
        check("no flowos on PATH: exit 0", r.returncode == 0)
        check(
            "no flowos on PATH: says the phrase was NOT redeemed",
            "NOT redeemed" in context(r) and "paste it again" in context(r),
        )

        r = prompt(PHRASE, FAKE_SLEEP="5", FLOWOS_GRANT_REDEEM_TIMEOUT="1")
        check(
            "a slow daemon: exit 0 and says so",
            r.returncode == 0 and "did not answer" in context(r),
        )

        for bad in ("", "not json", "[]", "null", '{"prompt": 7}'):
            reset()
            r = hook(bad)
            check(
                f"payload {bad!r}: exit 0, silent", r.returncode == 0 and r.stdout == ""
            )

        # --- the log holds outcomes and never a phrase
        text = Path(state, "flowos-grant-redeem", "log.jsonl").read_text()
        check("outcomes are logged", "redeem-ok" in text and "redeem-refused" in text)
        check(
            "the log never holds a phrase",
            "AAAAAAAA" not in text and "grant:" not in text,
        )
        check(
            "the log carries 8 characters of the session",
            SESSION[:8] in text and SESSION not in text,
        )

    print(f"{'FAILED' if failures else 'OK'}: {len(failures)} failure(s)")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
