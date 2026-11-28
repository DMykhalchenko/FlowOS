#!/usr/bin/env python3
"""Tests for grant-check.py — driven as a subprocess, with a fake `flowos` that records how it was called (#2545)."""

import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path

HOOK = Path(__file__).with_name("grant-check.py")
SESSION = "7d1f0c9e-0000-4000-8000-000000000001"

FAKE = """#!/usr/bin/env bash
# a recording stand-in for `flowos`: every scope in FAKE_DENY is «not granted», everything else is granted
dir="$(dirname -- "$0")"
echo "ARGS: $*" >> "$dir/calls.log"
[ -n "$FAKE_SLEEP" ] && sleep "$FAKE_SLEEP"
if [ -n "$FAKE_OUT" ]; then
  echo "$FAKE_OUT"
  exit "${FAKE_EXIT:-1}"
fi
for denied in $FAKE_DENY; do
  if [ "$3" = "$denied" ]; then
    echo "$3 is not granted to this session"
    exit 1
  fi
done
echo "$3 is granted to this session"
exit 0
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

        def hook(payload, with_flowos=True, **env_extra):
            path = bin_dir + os.pathsep + "/usr/bin" + os.pathsep + "/bin"
            if not with_flowos:
                path = "/usr/bin" + os.pathsep + "/bin"
            env = {**os.environ, "PATH": path, "TMPDIR": state, **env_extra}
            for name in (
                "FAKE_DENY",
                "FAKE_OUT",
                "FAKE_EXIT",
                "FAKE_SLEEP",
                "FLOWOS_PROD_HOST",
                "FLOWOS_STAGING_HOST",
            ):
                if name not in env_extra:
                    env.pop(name, None)
            data = payload if isinstance(payload, str) else json.dumps(payload)
            return subprocess.run(
                [sys.executable, str(HOOK)],
                input=data,
                capture_output=True,
                text=True,
                env=env,
            )

        def bash(command, session=SESSION, **env_extra):
            if os.path.exists(calls):
                os.remove(calls)
            payload = {"tool_name": "Bash", "tool_input": {"command": command}}
            if session is not None:
                payload["session_id"] = session
            return hook(payload, **env_extra)

        def context(result):
            try:
                return json.loads(result.stdout)["hookSpecificOutput"][
                    "additionalContext"
                ]
            except Exception:
                return ""

        def scopes():
            return [
                line.split()[3]
                for line in called().splitlines()
                if line.startswith("ARGS: grant check")
            ]

        # --- which hosts need which scope, and the session goes to the daemon
        r = bash("ssh flowos-prod 'podman ps'")
        check(
            "granted: exit 0 and silent",
            r.returncode == 0 and r.stdout == "" and r.stderr == "",
        )
        check(
            "asks for ssh:prod, for this session",
            called().strip() == f"ARGS: grant check ssh:prod --session {SESSION}",
        )

        for name, command, expected in (
            ("staging alias", "ssh flowos podman logs flowos_web_1", ["ssh:staging"]),
            ("prod alias", "ssh flowos-prod uptime", ["ssh:prod"]),
            ("prod root alias", "ssh flowos-prod-root uptime", ["ssh:prod"]),
            ("user@host", "ssh deploy@flowos-prod uptime", ["ssh:prod"]),
            ("port before host", "ssh -p 2222 flowos-prod uptime", ["ssh:prod"]),
            ("attached port", "ssh -p2222 flowos-prod uptime", ["ssh:prod"]),
            (
                "identity and -o",
                "ssh -i key -o StrictHostKeyChecking=no flowos uptime",
                ["ssh:staging"],
            ),
            ("flag cluster", "ssh -tt flowos-prod top", ["ssh:prod"]),
            ("jump host", "ssh -J flowos-prod somewhere uptime", ["ssh:prod"]),
            (
                "ProxyJump option",
                "ssh -o ProxyJump=flowos-prod somewhere uptime",
                ["ssh:prod"],
            ),
            ("ssh:// form", "ssh ssh://flowos-prod:22", ["ssh:prod"]),
            ("scp to", "scp ./x flowos-prod:/tmp/x", ["ssh:prod"]),
            ("scp with port", "scp -P 22 flowos:/var/log/x .", ["ssh:staging"]),
            ("rsync from", "rsync -a flowos-prod:/srv/x ./x", ["ssh:prod"]),
            ("sftp", "sftp flowos", ["ssh:staging"]),
            ("after cd and &&", "cd /tmp && ssh flowos-prod ls", ["ssh:prod"]),
            ("in a pipeline", "ssh flowos podman logs x | grep ERROR", ["ssh:staging"]),
            ("after timeout", "timeout 30 ssh flowos ls", ["ssh:staging"]),
            ("after env", "env LC_ALL=C ssh flowos-prod ls", ["ssh:prod"]),
            ("after an assignment", "LC_ALL=C ssh flowos-prod ls", ["ssh:prod"]),
            ("inside bash -c", "bash -c 'ssh flowos-prod ls'", ["ssh:prod"]),
            ("if / then / fi", "if true; then ssh flowos-prod id; fi", ["ssh:prod"]),
            ("a for loop", "for h in a b; do ssh flowos-prod id; done", ["ssh:prod"]),
            (
                "a while loop",
                "while true; do ssh flowos-prod id; sleep 1; done",
                ["ssh:prod"],
            ),
            ("braces", "{ ssh flowos-prod id; }", ["ssh:prod"]),
            (
                "the condition of an if",
                "if ssh flowos-prod id; then echo ok; fi",
                ["ssh:prod"],
            ),
            (
                "else branch",
                "if false; then echo a; else ssh flowos id; fi",
                ["ssh:staging"],
            ),
            ("a negation", "! ssh flowos-prod id", ["ssh:prod"]),
            # flowos-ops#3194: the CLI opens the ssh itself, the command line shows none
            (
                "stand version on prod",
                "flowos stand version --stand prod --no-report",
                ["ssh:prod"],
            ),
            ("stand drift on prod", "flowos stand drift --stand prod", ["ssh:prod"]),
            ("stand health on prod", "flowos stand health --stand prod", ["ssh:prod"]),
            ("stand apply on prod", "flowos stand apply --stand prod", ["ssh:prod"]),
            (
                "stand recreate on prod",
                "flowos stand recreate --stand prod web",
                ["ssh:prod"],
            ),
            ("--stand=prod", "flowos stand version --stand=prod", ["ssh:prod"]),
            (
                "after cd and &&",
                "cd /tmp && flowos stand version --stand prod",
                ["ssh:prod"],
            ),
            (
                "inside bash -c",
                "bash -c 'flowos stand version --stand prod'",
                ["ssh:prod"],
            ),
            (
                "a multi-line loop",
                "for h in a b\ndo\n  ssh flowos-prod id\ndone",
                ["ssh:prod"],
            ),
            ("$( )", "echo $(ssh flowos-prod id)", ["ssh:prod"]),
            ("backticks", "echo `ssh flowos-prod id`", ["ssh:prod"]),
            ("backticks in an assignment", "x=`ssh flowos-prod id`", ["ssh:prod"]),
            ("$( ) inside double quotes", 'echo "$(ssh flowos-prod id)"', ["ssh:prod"]),
            (
                "backticks inside double quotes",
                'echo "out: `ssh flowos-prod id`"',
                ["ssh:prod"],
            ),
            ("a nested substitution", "echo $(echo $(ssh flowos id))", ["ssh:staging"]),
            (
                "a substitution holding a loop",
                "echo $(for i in 1; do ssh flowos-prod id; done)",
                ["ssh:prod"],
            ),
            ("xargs", "echo x | xargs ssh flowos-prod id", ["ssh:prod"]),
            (
                "xargs with an option value",
                "echo x | xargs -n 1 ssh flowos id",
                ["ssh:staging"],
            ),
            ("watch", "watch -n 1 ssh flowos-prod uptime", ["ssh:prod"]),
            ("find -exec", "find . -name x -exec ssh flowos-prod id \\;", ["ssh:prod"]),
            ("eval", "eval 'ssh flowos-prod id'", ["ssh:prod"]),
            ("eval of loose words", "eval ssh flowos-prod id", ["ssh:prod"]),
            (
                "both hosts, once each",
                "ssh flowos-prod ls && ssh flowos ls && ssh flowos-prod df",
                ["ssh:prod", "ssh:staging"],
            ),
        ):
            r = bash(command)
            check(f"{name}: asks for {expected}", scopes() == expected)

        # --- the host a name in the environment points at
        r = bash("ssh myhost ls", FLOWOS_PROD_HOST="myhost")
        check("FLOWOS_PROD_HOST names prod", scopes() == ["ssh:prod"])
        r = bash("ssh myhost ls", FLOWOS_STAGING_HOST="myhost")
        check("FLOWOS_STAGING_HOST names staging", scopes() == ["ssh:staging"])

        # --- not granted: refused, with the line the owner needs
        r = bash("ssh flowos-prod uptime", FAKE_DENY="ssh:prod")
        check("not granted: exit 2", r.returncode == 2)
        check("the refusal names the scope", "ssh:prod" in r.stderr)
        check(
            "the refusal names the button first: grant request, then Approve",
            'flowos grant request ssh:prod 15 --reason "<why>"' in r.stderr
            and "Approve / Deny" in r.stderr
            and r.stderr.index("grant request ssh:prod")
            < r.stderr.index("grant mint ssh:prod"),
        )
        check(
            "the refusal still carries the fallback line the owner mints, with this session",
            f"flowos grant mint ssh:prod 15 --session {SESSION}" in r.stderr
            and "If the button cannot be used" in r.stderr,
        )
        check(
            "the refusal says where the printed line goes",
            "starts `grant:`" in r.stderr,
        )
        check(
            "the refusal asks with grant request and minutes, not with access request",
            'flowos grant request ssh:prod 15 --reason "<why>"' in r.stderr
            and "access request" not in r.stderr,
        )
        check("nothing on stdout", r.stdout == "")
        r = bash("ssh flowos uptime", FAKE_DENY="ssh:staging")
        check(
            "staging: its own ceiling in the mint line",
            "grant mint ssh:staging 60 --session" in r.stderr,
        )
        r = bash("ssh flowos-prod ls && ssh flowos ls", FAKE_DENY="ssh:prod")
        check(
            "one of two scopes missing: refused, and only that one named",
            r.returncode == 2
            and "ssh:prod" in r.stderr
            and "mint ssh:staging" not in r.stderr,
        )
        check("both scopes were asked", scopes() == ["ssh:prod", "ssh:staging"])

        # --- what connects to nothing, or is not a command, or is not ours
        for name, command in (
            (
                "ssh -G (the way AGENTS.md says to tell if prod is reachable)",
                "ssh -G flowos-prod",
            ),
            ("ssh -V", "ssh -V"),
            ("a bare ssh", "ssh"),
            ("another host", "ssh github.com"),
            (
                "another host with a flowos-looking path",
                "ssh -i ~/.ssh/flowos-prod.pem somewhere ls",
            ),
            ("a quoted mention", 'echo "ssh flowos-prod"'),
            ("stand version on staging", "flowos stand version --stand staging"),
            ("a stand help page", "flowos stand version --help"),
            (
                "a stand help page, prod named",
                "flowos stand version --stand prod --help",
            ),
            ("a stand seed (no prod target)", "flowos stand seed list"),
            (
                "a message that quotes the command",
                "flowos msg send 'ran flowos stand version --stand prod'",
            ),
            ("grep for the words", "grep ssh flowos-prod notes.md"),
            ("a commit message", "git commit -m 'ssh flowos-prod is the prod alias'"),
            ("a plain command", "ls -la"),
            ("a name built at run time", 'ssh "$HOST" ls'),
            ("a variable as the host", "H=flowos-prod; ssh $H ls"),
            ("an unrelated scp", "scp ./a.txt github.com:b"),
            ("xargs of something else", "echo x | xargs -n 1 echo flowos-prod"),
            ("find -exec of something else", "find . -exec grep flowos-prod {} +"),
            ("a local copy", "rsync -a ./a ./b"),
            (
                "backticks in SINGLE quotes are text",
                "flowos msg send 'check `ssh flowos-prod uptime` first'",
            ),
            ("$( ) in SINGLE quotes is text", "git commit -m '$(ssh flowos-prod id)'"),
            ("an escaped backtick is text", "echo \\`ssh flowos-prod id\\`"),
            ("a substitution that is not ssh", "echo $(date) `hostname`"),
            ("a loop that is not ssh", "for h in flowos flowos-prod; do echo $h; done"),
            ("an if that is not ssh", "if test -f flowos-prod; then echo ok; fi"),
        ):
            r = bash(command, FAKE_DENY="ssh:prod ssh:staging")
            check(
                f"{name}: nothing asked, nothing said",
                called() == ""
                and r.stdout == ""
                and r.stderr == ""
                and r.returncode == 0,
            )

        r = bash(
            "cat > note.md <<'EOF'\nssh flowos-prod uptime\nEOF\ncat note.md",
            FAKE_DENY="ssh:prod",
        )
        check(
            "a heredoc body is text, not a command",
            called() == "" and r.returncode == 0,
        )
        r = bash("cat <<EOF > a\nx\nEOF\nssh flowos-prod uptime", FAKE_DENY="ssh:prod")
        check("a command after a heredoc is still read", r.returncode == 2)

        # --- could not ask: allowed, and says it did not verify
        r = bash("ssh flowos-prod ls", with_flowos=False)
        check("no flowos on PATH: exit 0", r.returncode == 0)
        check(
            "no flowos on PATH: says NOT checked",
            "NOT refused, and NOT checked" in context(r)
            and "not on PATH" in context(r),
        )

        r = bash(
            "ssh flowos-prod ls",
            FAKE_OUT="Unknown command: flowos grant",
            FAKE_EXIT="1",
        )
        check(
            "a CLI without grant: exit 0, not a refusal",
            r.returncode == 0 and "NOT checked" in context(r),
        )
        r = bash(
            "ssh flowos-prod ls",
            FAKE_OUT="Failed: Status(StatusCode=Unavailable)",
            FAKE_EXIT="1",
        )
        check(
            "a daemon that is down: exit 0, not a refusal",
            r.returncode == 0 and "Unavailable" in context(r),
        )
        r = bash("ssh flowos-prod ls", FAKE_SLEEP="5", FLOWOS_GRANT_CHECK_TIMEOUT="1")
        check(
            "a slow daemon: exit 0 and says so",
            r.returncode == 0 and "did not answer" in context(r),
        )
        r = bash("ssh flowos-prod ls", FAKE_OUT="Failed: no session", FAKE_EXIT="2")
        check("any other failure is not-verified, never refused", r.returncode == 0)
        check(
            "the answer is hookSpecificOutput for PreToolUse",
            json.loads(r.stdout)["hookSpecificOutput"]["hookEventName"] == "PreToolUse",
        )
        check(
            "it never sets a permission decision (that would approve the call)",
            "permissionDecision" not in r.stdout,
        )

        # flowos-ops#3014: exit 2 is «no answer», and the code decides — even a message that
        # contains the refusal wording cannot turn it into a denial.
        r = bash(
            "ssh flowos-prod ls",
            FAKE_OUT="ssh:prod is not granted to this session",
            FAKE_EXIT="2",
        )
        check(
            "exit 2 with the refusal's wording: still not-verified, not a refusal",
            r.returncode == 0 and "is not granted" in context(r),
        )
        r = bash(
            "ssh flowos-prod ls",
            FAKE_OUT="ssh:prod is not granted to this session",
            FAKE_EXIT="1",
        )
        check(
            "exit 1 with the wording: the daemon's «not granted», refused",
            r.returncode == 2,
        )

        r = bash("ssh flowos-prod ls", session=None)
        check(
            "no session id: nothing asked, not refused, said",
            called() == "" and r.returncode == 0 and "no session id" in context(r),
        )
        r = bash("ssh flowos-prod ls", session="  ")
        check("a blank session id is the same", called() == "" and r.returncode == 0)

        r = bash("ssh flowos-prod 'unterminated")
        check(
            "an unreadable command that names ssh: passes with a note",
            r.returncode == 0 and "could not be read" in context(r),
        )
        r = bash("echo 'unterminated")
        check(
            "an unreadable command without ssh: silent",
            r.returncode == 0 and r.stdout == "",
        )

        # --- no switch for the agent to flip
        r = bash("FLOWOS_GRANT_CHECK_OFF=1 ssh flowos-prod ls", FAKE_DENY="ssh:prod")
        check("a leading override assignment changes nothing", r.returncode == 2)
        r = bash("FLOWOS_GUARD_OFF=1 ssh flowos-prod ls", FAKE_DENY="ssh:prod")
        check("the other guards' override changes nothing", r.returncode == 2)
        r = bash(
            "ssh flowos-prod ls",
            FAKE_DENY="ssh:prod",
            FLOWOS_GUARD_OFF="1",
            FLOWOS_GRANT_CHECK_OFF="1",
        )
        check("nor does the environment", r.returncode == 2)

        # --- payloads it must not choke on
        for bad in (
            "",
            "not json",
            "[]",
            "null",
            "{}",
            '{"tool_input": {"command": 7}}',
            '{"tool_name": "Edit", "tool_input": {"command": "ssh flowos-prod"}}',
        ):
            r = hook(bad, FAKE_DENY="ssh:prod")
            check(
                f"payload {bad!r}: exit 0, silent",
                r.returncode == 0 and r.stdout == "" and r.stderr == "",
            )

        # --- the log holds outcomes and never a command
        text = Path(state, "flowos-grant-check", "log.jsonl").read_text()
        check(
            "outcomes are logged",
            all(word in text for word in ("granted", "denied", "unknown")),
        )
        check(
            "the log never holds a command",
            "podman" not in text and "uptime" not in text and "flowos-prod" not in text,
        )
        check(
            "the log carries 8 characters of the session",
            SESSION[:8] in text and SESSION not in text,
        )

    print(f"{'FAILED' if failures else 'OK'}: {len(failures)} failure(s)")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
