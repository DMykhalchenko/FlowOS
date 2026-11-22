#!/usr/bin/env python3
"""PreToolUse(Bash, `if: Bash(flowos *)`) gate — no claiming or closing work without the team-chat watch.

The Slack stream carries peer dispatches, collision flags and CI/deploy alerts (AGENTS.md → Team chat).
The SessionStart banner already says when no watch is running, and sessions still start work without one:
a warning that can be scrolled past is not a start procedure. So the verbs that CLAIM or CLOSE work are
refused until this session has a watch it can read:

    flowos issue start | issue finish | plan next | pr open

Reads and everything else pass, and so does `flowos msg watch` itself — the refusal names the exact
Monitor call, so the way out is one tool call.

"Has a watch" means a `flowos msg watch` whose nearest `claude` ancestor is OUR nearest `claude` ancestor
(the same ownership test as watch-ownership.sh / session-bootstrap.sh): a watch started by an earlier
session or detached with nohup delivers to nobody and does not count (#2504). Unknown is not a refusal:
if our own claude ancestor cannot be resolved, or `ps`/`pgrep` fail, the gate stays open — a guard that
cannot read its input must not wedge work it cannot judge.

Override: a leading `FLOWOS_WATCH_GATE_OFF=1 <cmd>` assignment (logged nowhere; the refusal is the record
that it was skipped on purpose) or the same variable in the environment. Not applied in cloud sessions
(`CLAUDE_CODE_REMOTE=true` has no flowos team chat).
"""

import json
import os
import re
import shlex
import subprocess
import sys

_VERBS = (
    ("issue", "start"),
    ("issue", "finish"),
    ("plan", "next"),
    ("pr", "open"),
)

RECIPE = (
    'Start the watch first: Monitor(command: "flowos msg watch --takeover", description: "Team chat '
    '(Slack) — peer coordination + CI/deploy alerts", timeout_ms: 1800000), then '
    '`flowos msg send "<session-name> ready — starting work"`. A Monitor lives 30 minutes at most: '
    "start it again on its expiry notice. Do not nohup it or wrap it in a loop (CLAUDE.md → Coordination watch)."
)


def claimed_verb(command: str):
    """The (group, verb) of the FIRST flowos command in `command` when it claims or closes work, else None."""
    try:
        words = shlex.split(command, comments=False, posix=True)
    except ValueError:
        return None
    i = 0
    while i < len(words) and re.fullmatch(r"[A-Za-z_][A-Za-z0-9_]*=.*", words[i]):
        i += 1
    if i < len(words) and words[i] == "flowos":
        # a flag's value (`--repo owner/name`) is not the group or the verb; it carries a slash
        rest = [w for w in words[i + 1 :] if not w.startswith("-") and "/" not in w][:2]
        if len(rest) == 2 and tuple(rest) in _VERBS:
            return tuple(rest)
    return None


def overridden(command: str) -> bool:
    if os.environ.get("FLOWOS_WATCH_GATE_OFF") == "1":
        return True
    return re.match(r"\s*(?:\w+=\S*\s+)*FLOWOS_WATCH_GATE_OFF=1\b", command) is not None


def _ps(args):
    out = subprocess.run(["ps", *args], capture_output=True, text=True, timeout=3)
    return out.stdout.strip()


def nearest_claude_ancestor(pid: int):
    # flowos-ops#3062: the ancestry is injectable, so the test does not depend on whether the host that runs it is itself inside a Claude
    # session (it passed outside one and failed inside one). `none` = no claude ancestor; a number = every process descends from that pid.
    injected = os.environ.get("FLOWOS_WATCH_GATE_CLAUDE_PID", "").strip()
    if injected == "none":
        return None
    if injected.isdigit():
        return int(injected)
    seen = 0
    while pid > 1 and seen < 40:
        seen += 1
        if "claude" in _ps(["-o", "comm=", "-p", str(pid)]):
            return pid
        ppid = _ps(["-o", "ppid=", "-p", str(pid)])
        if not ppid.isdigit():
            return None
        pid = int(ppid)
    return None


def has_own_watch():
    """True / False when it can be told, None when it cannot (→ the gate stays open)."""
    try:
        mine = nearest_claude_ancestor(os.getpid())
        if mine is None:
            return None
        found = subprocess.run(
            ["pgrep", "-f", os.environ.get("FLOWOS_WATCH_PATTERN", "flowos msg watch")],
            capture_output=True,
            text=True,
            timeout=3,
        )
        for pid in found.stdout.split():
            if int(pid) != os.getpid() and nearest_claude_ancestor(int(pid)) == mine:
                return True
        return False
    except Exception:
        return None


def decide(command: str, own_watch):
    """(exit_code, stderr message). `own_watch` is has_own_watch()'s answer, injected so tests need no processes."""
    verb = claimed_verb(command)
    if verb is None or overridden(command):
        return 0, ""
    if own_watch is not False:
        return 0, ""
    return 2, (
        f"watch-gate: `flowos {verb[0]} {verb[1]}` is refused — this session has no `flowos msg watch` it "
        f"can read, so it would claim or close work blind to peer dispatches, collision flags and "
        f"CI/deploy alerts (AGENTS.md → Team chat (Slack)). {RECIPE} "
        f"Genuine exception: a leading FLOWOS_WATCH_GATE_OFF=1."
    )


def main():
    try:
        payload = json.loads(sys.stdin.read())
    except Exception:
        return 0
    if os.environ.get("CLAUDE_CODE_REMOTE") == "true":
        return 0
    command = (payload.get("tool_input") or {}).get("command") or ""
    if claimed_verb(command) is None:
        return 0
    code, message = decide(command, has_own_watch())
    if message:
        print(message, file=sys.stderr)
    return code


if __name__ == "__main__":
    sys.exit(main())
