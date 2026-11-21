#!/usr/bin/env python3
"""Tests for grant-key-issue.py — driven as a subprocess, with a fake `flowos` that records how it was called (#2545)."""

import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path

HOOK = Path(__file__).with_name("grant-key-issue.py")
SESSION = "7d1f0c9e-0000-4000-8000-000000000001"
THE_KEY = "kK3-this-is-a-key-that-must-never-be-printed-anywhere-0123456789"

FAKE = """#!/usr/bin/env bash
# a recording stand-in for `flowos`
dir="$(dirname -- "$0")"
echo "ARGS: $*" >> "$dir/calls.log"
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

        def called():
            return Path(calls).read_text() if os.path.exists(calls) else ""

        def hook(payload, with_flowos=True, strict="1", **env_extra):
            path = bin_dir + os.pathsep + "/usr/bin" + os.pathsep + "/bin"
            if not with_flowos:
                path = "/usr/bin" + os.pathsep + "/bin"
            env = {**os.environ, "PATH": path, "TMPDIR": state, **env_extra}
            for name in ("FAKE_EXIT", "FAKE_OUT", "FAKE_SLEEP", "FLOWOS_GRANT_STRICT"):
                if name not in env_extra:
                    env.pop(name, None)
            if strict is not None:
                env["FLOWOS_GRANT_STRICT"] = strict
            data = payload if isinstance(payload, str) else json.dumps(payload)
            return subprocess.run(
                [sys.executable, str(HOOK)],
                input=data,
                capture_output=True,
                text=True,
                env=env,
            )

        def start(source="startup", session=SESSION, **kw):
            if os.path.exists(calls):
                os.remove(calls)
            payload = {"hook_event_name": "SessionStart", "source": source}
            if session is not None:
                payload["session_id"] = session
            return hook(payload, **kw)

        def context(result):
            try:
                return json.loads(result.stdout)["hookSpecificOutput"][
                    "additionalContext"
                ]
            except Exception:
                return ""

        # --- a strict session asks for its key, for the session of the payload
        r = start()
        check("exit 0", r.returncode == 0)
        check(
            "asked for this session's key",
            called().strip() == f"ARGS: grant key issue --session {SESSION}",
        )
        check(
            "the answer is hookSpecificOutput for SessionStart",
            json.loads(r.stdout)["hookSpecificOutput"]["hookEventName"]
            == "SessionStart",
        )
        check(
            "it says the session is strict",
            context(r).startswith(
                "grant-key-issue (the hook, not the owner's words): strict:"
            ),
        )

        for value in ("true", "TRUE", "yes", " 1 "):
            r = start(strict=value)
            check(f"FLOWOS_GRANT_STRICT={value!r} counts", called() != "")

        # --- not strict: nothing asked, nothing said
        for value in (None, "", "0", "false", "no", "maybe"):
            r = start(strict=value)
            check(
                f"FLOWOS_GRANT_STRICT={value!r}: nothing asked, nothing said",
                called() == "" and r.stdout == "" and r.returncode == 0,
            )

        # --- a start that keeps its session asks for nothing
        for source in ("resume", "compact", "RESUME"):
            r = start(source=source)
            check(
                f"source {source!r}: nothing asked", called() == "" and r.stdout == ""
            )
        for source in ("startup", "clear", None):
            r = start(source=source)
            check(f"source {source!r}: asked", called() != "")

        # --- no session id
        for session in (None, "", "   "):
            r = start(session=session)
            check(f"session {session!r}: nothing asked", called() == "")
            check(f"session {session!r}: says NOT strict", "NOT strict" in context(r))

        # --- the key is never printed, whatever the CLI echoes
        r = start(
            FAKE_OUT="Key issued for this session until 2026-11-22 10:00Z, stored at /run/user/1000/flowos-session-keys/x (mode 600)."
        )
        check(
            "the CLI's own line is passed on",
            "stored at /run/user/1000/flowos-session-keys/x" in context(r),
        )
        r = start(FAKE_OUT="x" * 2000)
        check("long output is cut", len(context(r)) < 700)

        # --- it can only ask: a refusal or a failure is said, as «NOT strict»
        r = start(
            FAKE_EXIT="1",
            FAKE_OUT="Refused (KeyAfterGrant): this session has held a grant",
        )
        check("a refusal: exit 0", r.returncode == 0)
        check(
            "a refusal: says NOT strict and why",
            "NOT strict" in context(r) and "KeyAfterGrant" in context(r),
        )
        check(
            "a refusal: says the grants count without a key",
            "count without one" in context(r),
        )

        r = start(with_flowos=False)
        check(
            "no flowos on PATH: exit 0, says NOT strict",
            r.returncode == 0
            and "NOT strict" in context(r)
            and "not on PATH" in context(r),
        )

        r = start(FAKE_SLEEP="5", FLOWOS_GRANT_KEY_TIMEOUT="1")
        check(
            "a slow daemon: exit 0 and says so",
            r.returncode == 0
            and "did not answer" in context(r)
            and "NOT strict" in context(r),
        )

        # --- payloads it must not choke on
        for bad in ("", "not json", "[]", "null"):
            if os.path.exists(calls):
                os.remove(calls)
            r = hook(bad)
            check(
                f"payload {bad!r}: exit 0, silent, nothing asked",
                r.returncode == 0 and r.stdout == "" and called() == "",
            )

        # --- the log holds outcomes and 8 characters of the session
        text = Path(state, "flowos-grant-key-issue", "log.jsonl").read_text()
        check("outcomes are logged", "issued" in text and "failed" in text)
        check(
            "the log carries 8 characters of the session, never the whole id",
            SESSION[:8] in text and SESSION not in text,
        )
        check("no key ever reached the log", THE_KEY not in text)

    print(f"{'FAILED' if failures else 'OK'}: {len(failures)} failure(s)")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
