#!/usr/bin/env python3
"""PostToolUseFailure — a log of the tool calls that failed, for the retro-improver (flowos-ops#3061).

A failed tool call fires `PostToolUseFailure`, which nothing subscribed to, so the only trace of «this command fails every time» was a
`tool_result` the digest had to guess was an error. This writes one row per failure: the time, 8 characters of the session, the tool, the command
FAMILY (`git push`, `flowos pr`, `dotnet test`, never the arguments) and the first line of the error, scrubbed of secret shapes and cut short.
`retro-improve.py` reads the session's file into its digest («Tool failures by command»). Write-only, so it runs async; it prints nothing.

What this event cannot give: a failure of a HOOK (a guard that errored) is not a tool failure and is not here — the rate per hook the issue asks
for is not observable from this event, and `--report` says so instead of printing a zero.

State `$TMPDIR/flowos-tool-failures/<session>.jsonl`. `--report [session]` prints counts by tool and command family. Fail-open.
"""

import importlib.util
import json
import os
import re
import sys
import time

HOOK_NAME = "flowos-tool-failures"
_FAMILY_VERBS = {
    "flowos",
    "git",
    "gh",
    "dotnet",
    "podman",
    "docker",
    "npm",
    "pwsh",
    "kubectl",
}


def base():
    return os.path.join(os.environ.get("TMPDIR", "/tmp"), HOOK_NAME)


def log_path(session):
    return os.path.join(
        base(), re.sub(r"[^A-Za-z0-9_.-]", "_", session or "unknown") + ".jsonl"
    )


def scrub(text):
    """One scrub for the whole family: retro-improve's, so a secret shape added there is hidden here too."""
    try:
        path = os.path.join(
            os.path.dirname(os.path.abspath(__file__)), "retro-improve.py"
        )
        spec = importlib.util.spec_from_file_location("retro_improve_scrub", path)
        module = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(module)
        return module.scrub(text)
    except Exception:
        return re.sub(r"[A-Za-z0-9_\-]{24,}", "[redacted]", text)


def family(tool, tool_input):
    """`git push` for a Bash command that starts with git push; the tool name for any other tool. Never the arguments."""
    if tool != "Bash" or not isinstance(tool_input, dict):
        return tool
    command = tool_input.get("command")
    if not isinstance(command, str):
        return tool
    words = [
        w
        for w in command.strip().split()
        if "=" not in w.split("/")[0] or w.startswith("-")
    ]
    if not words:
        return tool
    head = os.path.basename(words[0])
    if head in _FAMILY_VERBS and len(words) > 1 and not words[1].startswith("-"):
        return f"{head} {words[1]}"[:40]
    return head[:40]


def row(payload):
    error = payload.get("error")
    error = (
        error
        if isinstance(error, str)
        else json.dumps(error, ensure_ascii=False)
        if error
        else ""
    )
    first = error.strip().splitlines()[0] if error.strip() else ""
    return {
        "at": int(time.time()),
        "session": str(payload.get("session_id") or "")[:8],
        "tool": str(payload.get("tool_name") or "?")[:40],
        "family": family(payload.get("tool_name"), payload.get("tool_input")),
        "error": scrub(first)[:120],
    }


def counts(session=None):
    by = {}
    try:
        names = (
            [log_path(session)]
            if session
            else [os.path.join(base(), n) for n in os.listdir(base())]
        )
        for name in names:
            with open(name, encoding="utf-8") as fh:
                for line in fh:
                    try:
                        r = json.loads(line)
                    except ValueError:
                        continue
                    key = (r.get("tool", "?"), r.get("family", "?"))
                    by[key] = by.get(key, 0) + 1
    except OSError:
        pass
    return by


def main(argv=None):
    argv = argv if argv is not None else sys.argv
    if len(argv) > 1 and argv[1] == "--report":
        by = counts(argv[2] if len(argv) > 2 else None)
        top = sorted(by.items(), key=lambda kv: -kv[1])[:10]
        print(
            "tool-failures: "
            + (", ".join(f"{t}/{f}={n}" for (t, f), n in top) or "none")
            + " (per-hook failures are not observable from this event)"
        )
        return 0
    try:
        payload = json.load(sys.stdin)
    except Exception:
        return 0
    if not isinstance(payload, dict):
        return 0
    try:
        os.makedirs(base(), exist_ok=True)
        with open(
            log_path(str(payload.get("session_id") or "")), "a", encoding="utf-8"
        ) as fh:
            fh.write(json.dumps(row(payload), ensure_ascii=False) + "\n")
    except OSError:
        pass
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except SystemExit:
        raise
    except BaseException:
        sys.exit(0)
