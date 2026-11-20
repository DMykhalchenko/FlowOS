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
            "print(json.dumps({'result': os.environ.get('FAKE_RESULT', '1. Rule proposals\\n- entry'), 'total_cost_usd': 0.12}))\n",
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
                "timestamp": "2023-11-14T22:30:00Z",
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
                "timestamp": "2023-11-14T22:31:00Z",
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
                "a short session (minutes) does nothing",
                {"session_id": "a", "transcript_path": short_minutes},
                {},
            ),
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
            "tools are exactly Read Grep Glob on the command line",
            "--allowedTools" in argv
            and argv[argv.index("--allowedTools") + 1] == "Read Grep Glob",
        )
        check(
            "no write-capable tool anywhere in the arguments",
            not re.search(
                r"\b(Edit|Write|Bash|NotebookEdit)\b",
                " ".join(
                    argv[
                        argv.index("--allowedTools") : argv.index("--allowedTools") + 2
                    ]
                ),
            ),
        )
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
        noise_digest = next(project_state().glob("*/s5.digest.md")).read_text(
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
        call("--worker", {"session_id": "s2", "transcript_path": rich})
        digests = list(project_state().glob("*/s2.digest.md"))
        digest = digests[0].read_text(encoding="utf-8") if digests else ""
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
