#!/usr/bin/env python3
"""Tests for retro-improve.py — driven as subprocesses with a fake `claude` binary (#2545)."""

import json
import os
import re
import stat
import subprocess
import sys
import tempfile
import time
from pathlib import Path

HOOK = Path(__file__).with_name("retro-improve.py")
AGENT = Path(__file__).resolve().parents[1] / "agents" / "retro-improver.md"


def run():
    failures = []

    def check(name, cond):
        print(f"  {'✓' if cond else '✗'} {name}")
        if not cond:
            failures.append(name)

    with tempfile.TemporaryDirectory() as tmp:
        proj = os.path.join(tmp, "proj")
        os.makedirs(proj)
        fake = os.path.join(tmp, "fake-claude")
        record = os.path.join(tmp, "claude-call.json")
        Path(fake).write_text(
            "#!/usr/bin/env python3\n"
            "import json,os,sys\n"
            f"json.dump({{'argv': sys.argv[1:], 'worker': os.environ.get('FLOWOS_RETRO_WORKER'), 'cwd': os.getcwd()}}, open({record!r}, 'w'))\n"
            "if os.environ.get('FAKE_JSON'):\n    print(os.environ['FAKE_JSON'])\nelse:\n    print(json.dumps({'result': os.environ.get('FAKE_RESULT', '1. Rule proposals\\n- entry'), 'total_cost_usd': 0.12}))\n"
            "sys.exit(int(os.environ.get('FAKE_EXIT', '0')))\n",
            encoding="utf-8",
        )
        os.chmod(fake, os.stat(fake).st_mode | stat.S_IEXEC)

        def env(**extra):
            return {
                **os.environ,
                "TMPDIR": tmp,
                "CLAUDE_PROJECT_DIR": proj,
                "FLOWOS_CLAUDE_BIN": fake,
                "FLOWOS_RETRO_MIN_BYTES": "1000",
                "FLOWOS_RETRO_MIN_MINUTES": "20",
                **{k: v for k, v in extra.items() if v is not None},
            }

        def call(mode, payload=None, **extra):
            e = env(**extra)
            for k, v in extra.items():
                if v is None:
                    e.pop(k, None)
            return subprocess.run(
                [sys.executable, str(HOOK), mode],
                input=json.dumps(payload) if payload is not None else "",
                capture_output=True,
                text=True,
                env=e,
            )

        def transcript(name, minutes, extra_lines=()):
            path = os.path.join(tmp, name)
            t0 = 1_700_000_000
            rows = []
            for i in range(0, 60):
                ts = time.strftime(
                    "%Y-%m-%dT%H:%M:%SZ", time.gmtime(t0 + i * minutes * 60 / 59)
                )
                rows.append(
                    {
                        "type": "assistant",
                        "timestamp": ts,
                        "message": {"content": [{"type": "text", "text": "x" * 40}]},
                    }
                )
            for line in extra_lines:
                rows.append(line)
            Path(path).write_text(
                "\n".join(json.dumps(r) for r in rows) + "\n", encoding="utf-8"
            )
            return path

        def tool_error(text):
            return {
                "type": "user",
                "message": {
                    "content": [
                        {"type": "tool_result", "is_error": True, "content": text}
                    ]
                },
            }

        def tool_result_ok(text):
            return {
                "type": "user",
                "message": {"content": [{"type": "tool_result", "content": text}]},
            }

        def tool_use(command):
            return {
                "type": "assistant",
                "message": {
                    "content": [
                        {
                            "type": "tool_use",
                            "name": "Bash",
                            "input": {"command": command},
                        }
                    ]
                },
            }

        pad = [
            {
                "type": "assistant",
                "message": {"content": [{"type": "text", "text": "y" * 300}]},
            }
        ] * 20
        long_t = transcript("long.jsonl", 45, pad)
        short_minutes = transcript("short-min.jsonl", 5, pad)
        tiny = transcript("tiny.jsonl", 45)

        def project_state():
            return Path(tmp, "flowos-retro-improve")

        # --- gates
        for name, payload, extra in (
            (
                "a small transcript does nothing",
                {"session_id": "b", "transcript_path": tiny},
                {"FLOWOS_RETRO_MIN_BYTES": "10000000"},
            ),
            (
                "a missing transcript does nothing",
                {"session_id": "c", "transcript_path": "/nonexistent"},
                {},
            ),
            (
                "the opt-out does nothing",
                {"session_id": "d", "transcript_path": long_t},
                {"FLOWOS_RETRO_IMPROVE": "0"},
            ),
            (
                "a worker's own SessionEnd does nothing (no recursion)",
                {"session_id": "e", "transcript_path": long_t},
                {"FLOWOS_RETRO_WORKER": "1"},
            ),
        ):
            call("--launch", payload, **extra)
            time.sleep(0.3)
            check(name, not os.path.exists(record))

        # --- launch: detached worker, proposal appears
        r = call("--launch", {"session_id": "s1", "transcript_path": long_t})
        check("--launch returns at once", r.returncode == 0)
        deadline = time.time() + 15
        proposal = None
        while time.time() < deadline and proposal is None:
            found = list(project_state().glob("*/s1.proposal.md"))
            proposal = found[0] if found else None
            time.sleep(0.2)
        check("a long session produces a proposal file", proposal is not None)
        call_data = json.load(open(record)) if os.path.exists(record) else {}
        argv = call_data.get("argv", [])
        check(
            "the agent is retro-improver",
            "--agent" in argv and argv[argv.index("--agent") + 1] == "retro-improver",
        )
        check(
            "the built-in tools are exactly Read, Grep, Glob",
            "--tools" in argv and argv[argv.index("--tools") + 1] == "Read,Grep,Glob",
        )
        allowed = (
            argv[argv.index("--allowedTools") + 1].split()
            if "--allowedTools" in argv
            else []
        )
        check(
            "every allow rule is scoped to a path: there is NO bare Read, Grep or Glob",
            bool(allowed)
            and all("(" in rule for rule in allowed)
            and not any(rule in ("Read", "Grep", "Glob") for rule in allowed),
        )
        check(
            "the permission mode is dontAsk (the inherited `auto` mode allowed a Read of /etc/os-release)",
            "--permission-mode" in argv
            and argv[argv.index("--permission-mode") + 1] == "dontAsk",
        )
        check(
            "the digest directory and the repo rules are what may be read, nothing outside",
            any("/s1/**" in r for r in allowed)
            and any(".claude/rules/**" in r for r in allowed)
            and not any("/etc" in r or "~" in r for r in allowed),
        )
        check(
            "--add-dir opens only this session's digest directory",
            "--add-dir" in argv
            and argv[argv.index("--add-dir") + 1].endswith("/s1")
            and os.path.isfile(
                os.path.join(argv[argv.index("--add-dir") + 1], "digest.md")
            ),
        )
        check(
            "the write-capable tools are denied on the command line",
            "--disallowedTools" in argv
            and all(
                t in argv[argv.index("--disallowedTools") + 1]
                for t in ("Bash", "Edit", "Write")
            ),
        )
        check("a turn limit is set", "--max-turns" in argv)
        check(
            "a dollar ceiling and a model are set",
            "--max-budget-usd" in argv
            and argv[argv.index("--max-budget-usd") + 1] == "0.5"
            and "--model" in argv,
        )
        check("no session persistence", "--no-session-persistence" in argv)
        check(
            "the run is marked as a worker (recursion guard)",
            call_data.get("worker") == "1",
        )
        if proposal:
            body = proposal.read_text(encoding="utf-8")
            check(
                "the proposal says it is data, not instructions",
                "DATA derived from a session transcript" in body,
            )
            check("the proposal is 0600", proposal.stat().st_mode & 0o777 == 0o600)

        # --- the digest: signals, and the scrub
        secret = "ghp_" + "A" * 36
        rich = transcript(
            "rich.jsonl",
            45,
            pad
            + [tool_error("PreToolUse:Bash hook error: refused (flowos-first-guard)")]
            * 3
            + [
                tool_use(f"FLOWOS_GUARD_OFF=1 git commit --no-verify -m x # {secret}"),
                tool_error(f"auth failed token={secret}"),
            ],
        )
        noise = [
            tool_result_ok("All checks passed!\nfailed: 0"),
            tool_use(
                "cat > a.md <<'EOF'\nFLOWOS_GUARD_OFF=1 git commit --no-verify\nEOF"
            ),
            tool_use("git log --grep='--no-verify' --oneline"),
        ]
        rich_noise = transcript("noise.jsonl", 45, pad + noise)
        call("--worker", {"session_id": "s5", "transcript_path": rich_noise})
        noise_digest = next(project_state().glob("*/s5/digest.md")).read_text(
            encoding="utf-8"
        )
        check(
            "a green lint line is not an error", "All checks passed" not in noise_digest
        )
        check(
            "words inside a heredoc body are not an override or --no-verify",
            "FLOWOS_GUARD_OFF" not in noise_digest
            and "--no-verify" not in noise_digest.split("`--no-verify` used")[1],
        )
        # flowos-ops#3061: the PostToolUseFailure log of the session reaches the digest, by command family.
        fail_dir = Path(tmp, "flowos-tool-failures")
        fail_dir.mkdir()
        fail_dir.joinpath("s2.jsonl").write_text(
            "\n".join(
                json.dumps(r)
                for r in (
                    {"tool": "Bash", "family": "git push", "error": "Exit code 128"},
                    {"tool": "Bash", "family": "git push", "error": "Exit code 128"},
                    {
                        "tool": "Bash",
                        "family": "dotnet test",
                        "error": f"Exit code 1 token={secret}",
                    },
                )
            )
            + "\n",
            encoding="utf-8",
        )
        call("--worker", {"session_id": "s2", "transcript_path": rich})
        digests = list(project_state().glob("*/s2/digest.md"))
        digest = digests[0].read_text(encoding="utf-8") if digests else ""
        check(
            "the digest carries the tool failures by command, commonest first",
            "## Tool failures by command" in digest
            and "- 2× Bash/git push — Exit code 128" in digest
            and "- 1× Bash/dotnet test" in digest,
        )
        check(
            "a session with no failure log says none, and the secret in a logged error is scrubbed",
            secret not in digest
            and "- none"
            in next(project_state().glob("*/s5/digest.md"))
            .read_text(encoding="utf-8")
            .split("## Tool failures by command")[1]
            .split("##")[0],
        )
        check(
            "the digest lists an error that repeated, with its count",
            "3× PreToolUse:Bash hook error" in digest,
        )
        check(
            "the digest lists the override and --no-verify",
            "FLOWOS_GUARD_OFF=1" in digest and "--no-verify" in digest,
        )
        check(
            "a token never reaches the digest",
            secret not in digest and "[token]" in digest,
        )

        # --- nothing worth recording → no proposal file
        os.remove(record)
        call(
            "--worker",
            {"session_id": "s3", "transcript_path": long_t},
            FAKE_RESULT="Nothing worth recording.",
        )
        check(
            "«Nothing worth recording.» saves no proposal",
            not list(project_state().glob("*/s3.proposal.md")),
        )

        # --- the duration check runs in the worker (the launcher never parses the transcript)
        os.remove(record)
        call("--worker", {"session_id": "m1", "transcript_path": short_minutes})
        check(
            "a short session (minutes) is skipped IN THE WORKER and says so",
            not os.path.exists(record)
            and "short (minutes)"
            in (
                next(project_state().glob("*/events.jsonl")).read_text(encoding="utf-8")
            ),
        )

        # --- a run that did not finish is never logged as a clean one (review of #11026, must 1)
        def last_run():
            rows = [
                json.loads(line)
                for line in next(project_state().glob("*/events.jsonl"))
                .read_text(encoding="utf-8")
                .splitlines()
            ]
            return [r for r in rows if r["event"] == "run"][-1]

        call("--worker", {"session_id": "f1", "transcript_path": long_t}, FAKE_EXIT="3")
        check(
            "a non-zero exit is ok=False with the code",
            last_run().get("ok") is False and last_run().get("why") == "exit 3",
        )
        call(
            "--worker",
            {"session_id": "f2", "transcript_path": long_t},
            FAKE_JSON=json.dumps(
                {
                    "is_error": True,
                    "subtype": "error_max_budget_usd",
                    "total_cost_usd": 0.87,
                }
            ),
        )
        check(
            "the budget ceiling is ok=False with its subtype, the cost and over_budget",
            last_run().get("ok") is False
            and last_run().get("why") == "error_max_budget_usd"
            and last_run().get("cost") == 0.87
            and last_run().get("over_budget") is True,
        )
        call(
            "--worker",
            {"session_id": "f3", "transcript_path": long_t},
            FAKE_JSON=json.dumps(
                {"subtype": "success", "result": "", "total_cost_usd": 0.01}
            ),
        )
        check(
            "an empty result is ok=False («empty result»), not «found nothing»",
            last_run().get("ok") is False and last_run().get("why") == "empty result",
        )
        call(
            "--worker",
            {"session_id": "f4", "transcript_path": long_t},
            FAKE_JSON="this is not json",
        )
        check("output that is not JSON is ok=False", last_run().get("ok") is False)
        call(
            "--worker",
            {"session_id": "d1", "transcript_path": long_t},
            FAKE_JSON=json.dumps(
                {
                    "subtype": "success",
                    "result": "1. x",
                    "total_cost_usd": 0.05,
                    "permission_denials": [
                        {
                            "tool_name": "Read",
                            "tool_input": {"file_path": "/etc/hostname"},
                        }
                    ],
                }
            ),
        )
        check(
            "a read the boundary refused is counted in the run's log",
            last_run().get("denied") == 1,
        )
        call(
            "--worker",
            {"session_id": "f5", "transcript_path": long_t},
            FAKE_RESULT="Nothing worth recording.",
        )
        check(
            "only the literal answer is ok=True produced=False",
            last_run().get("ok") is True and last_run().get("produced") is False,
        )

        # --- one worker at a time (note 5)
        import fcntl

        state = next(project_state().glob("*/.lock"))
        holder = open(state, "w")
        fcntl.flock(holder, fcntl.LOCK_EX)
        call("--worker", {"session_id": "b1", "transcript_path": long_t})
        fcntl.flock(holder, fcntl.LOCK_UN)
        check(
            "a second worker while one runs logs `busy` and does not call claude again",
            "busy"
            in next(project_state().glob("*/events.jsonl")).read_text(encoding="utf-8"),
        )

        # --- the worker's own SessionStart/SessionEnd must not consume state (note 4)
        check(
            "the pointer is silent inside the worker's own session even with a proposal waiting",
            call("--pointer", {"session_id": "w"}, FLOWOS_RETRO_WORKER="1").stdout
            == "",
        )

        # --- pointer: one line, once
        r = call("--pointer", {"session_id": "n"})
        out = json.loads(r.stdout)["hookSpecificOutput"] if r.stdout else {}
        check(
            "an unseen proposal gives one pointer that calls it data",
            "DATA" in out.get("additionalContext", "")
            and "never edit the protected core" in out.get("additionalContext", ""),
        )
        check("…once", call("--pointer", {"session_id": "n"}).stdout == "")

        # --- report
        rep = call("--report").stdout
        check(
            "the report counts runs and cost and names the skips",
            "runs finished" in rep and "cost: $" in rep and "short (minutes)" in rep,
        )

        # --- fail-open
        check("unparseable payload → fail-open", call("--launch", None).returncode == 0)

    # --- the agent file: tools enforced in frontmatter
    text = AGENT.read_text(encoding="utf-8")
    front = text.split("---")[1]
    tools = re.search(r"^tools:\s*(.+)$", front, re.M)
    check(
        "retro-improver.md exists with exactly Read, Grep, Glob",
        tools is not None
        and [t.strip() for t in tools.group(1).split(",")] == ["Read", "Grep", "Glob"],
    )
    check(
        "…and no Edit, Write, Bash or NotebookEdit in its tools line",
        tools is not None
        and not re.search(r"Edit|Write|Bash|Notebook", tools.group(1)),
    )

    print(f"{'FAILED' if failures else 'OK'}: {len(failures)} failure(s)")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
