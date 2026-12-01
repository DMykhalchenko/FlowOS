#!/usr/bin/env python3
"""PostToolUse(Bash) — the next step of the task lifecycle, said once, where it is needed.

An agent should not have to open a help page to learn what comes after the command it just ran. After a
SUCCESSFUL

    flowos issue start  ->  git commit  ->  git push  ->  flowos pr open / issue finish

this prints the next command(s) and the one trap that step is known for, as `additionalContext` (plain
PostToolUse stdout never reaches the agent, #2545). The first step of the sequence — how to take or create
a task — is the SessionStart banner (`session-bootstrap.sh`).

Silent by design (the #3028 discipline): each stage speaks at most ONCE per session, so the fifth commit of
the day is not told how to commit. A stage whose command failed says nothing. Never blocks, fails open.
State: `$TMPDIR/flowos-stage-hint/<session>.json`. `--report [session]` prints how often each stage fired and, on a
second line, how many layer-scouts were started against the stacks that were opened (flowos-ops#3076).
"""

import glob
import json
import os
import re
import subprocess
import sys

STAGES = ("start", "commit", "push", "pr")

_START = re.compile(r"\bflowos\s+issue\s+start\s+(\d+)")
_COMMIT = re.compile(r"(?:^|[;&|]\s*)git\s+commit\b")
_PUSH = re.compile(r"(?:^|[;&|]\s*)git\s+push\b")
_PR = re.compile(r"\bflowos\s+(?:pr\s+open|issue\s+finish)\b")
# flowos-ops#3076 — a declared stack is the moment the layer-scout is for (.claude/rules/pr-chaining.md); nothing else reminded anyone of it.
_STACK_DECLARED = re.compile(r"--stack\b(?!\s*[=\s]\s*\d+\s*/)")
_STACK_LAYER = re.compile(r"--stack[=\s]+(\d+)\s*/\s*(\d+)")

# A positive marker per stage, not merely the absence of an error (the clear-remind rule).
_OK = {
    "start": re.compile(
        r"[Bb]ranch .* (?:created|switched)|Switched to|already on", re.S
    ),
    "commit": re.compile(r"\[[^\]\n]+ [0-9a-f]{7,}\]"),
    "push": re.compile(r"->|up-to-date|remote:"),
    "pr": re.compile(r"PR #\d+"),
}


def flowos_env():
    """The environment `flowos` is run in here: this hook parses its BOXED output, and flowos prints plain output by itself in an agent session (flowos-ops#2928), so the boxed form is asked for by name."""
    return {**os.environ, "FLOWOS_OUTPUT": "decorated"}


def stage_of(command: str):
    if _START.search(command):
        return "start"
    if _PR.search(command):
        return "pr"
    if _COMMIT.search(command):
        return "commit"
    if _PUSH.search(command):
        return "push"
    return None


def issue_number(command: str, cwd: str):
    m = _START.search(command)
    if m:
        return m.group(1)
    try:
        branch = subprocess.run(
            ["git", "-C", cwd or ".", "branch", "--show-current"],
            capture_output=True,
            text=True,
            timeout=3,
        ).stdout.strip()
    except Exception:
        return None
    m = re.search(r"-(\d+)$", branch)
    return m.group(1) if m else None


MAX_WIP = 3  # flowos-ops appsettings Gate.MaxWipPerAgent; the daemon's own refusal carries the real N/M


def held_count(n):
    """How many in_progress issues the holder of issue `n` has, or None when it cannot be told.

    `flowos issue list --status in_progress` prints a boxed table; the row of `n` names the holder, and the
    holder's rows are the slots used. A wrapped title leaves a row without a number, which is not counted.
    """
    try:
        out = subprocess.run(
            ["flowos", "issue", "list", "--status", "in_progress"],
            capture_output=True,
            text=True,
            timeout=8,
            env=flowos_env(),
        ).stdout
    except Exception:
        return None
    rows = []
    for line in out.splitlines():
        m = re.match(r"^[^0-9]*(\d+)\s+│.*│\s*([^│\s][^│]*?)\s*│\s*$", line)
        if m:
            rows.append((m.group(1), m.group(2).strip()))
    holder = next((who for num, who in rows if num == str(n)), None)
    if holder is None:
        return None
    return sum(1 for _, who in rows if who == holder)


def wip_note(n):
    if not n:
        return ""
    held = held_count(n)
    if held is None or held < MAX_WIP - 1:
        return ""
    return (
        f" WIP: you now hold {held}/{MAX_WIP} in_progress issues — at {MAX_WIP} the next `flowos issue start` is "
        f"refused. Open the PR of one (frees its slot), park one you wait on (`flowos issue block <N> --reason …`) "
        f"or release one you will not touch (`flowos issue release <N>`); a merge refreshes the rows it closes at once, "
        f"so a closed one still listed was closed on GitHub by hand — `flowos sync`. docs/process/wip-limit.md."
    )


def scout_note(stage: str, command: str):
    """(key, text) of the layer-scout reminder this command earns, or None. The key is claimed once per session so a stack of four layers reminds once per layer and no layer twice."""
    if stage == "start" and _STACK_DECLARED.search(command):
        return (
            "scout:start",
            "Stack declared. When you start writing layer 1, start the scout for layer 2 in the SAME turn — an `Agent` call with "
            '`subagent_type: "layer-scout"` (it reads, never edits; `.claude/rules/pr-chaining.md`) — if layer 2 is already decided. '
            "Not for a one-PR task, a layer whose design is still open, or one whose next step is a product question.",
        )
    if stage == "pr":
        m = _STACK_LAYER.search(command)
        if m and int(m.group(1)) < int(m.group(2)):
            k, n = int(m.group(1)), int(m.group(2))
            return (
                f"scout:pr:{k}",
                f"Layer {k}/{n} is open. If layer {k + 1} is decided and you have not started the layer-scout for it, start it now "
                '(`Agent`, `subagent_type: "layer-scout"`, `.claude/rules/pr-chaining.md`); a layer whose design is open or whose next step is a '
                "product question is not scouted.",
            )
    return None


def hint(stage: str, n):
    issue = f"#{n}" if n else "<N>"
    num = n or "<N>"
    if stage == "start":
        return (
            f"Next for {issue}: implement; read the design source first (class diagram / board). Commit with "
            f'`git add <path>…` then `git commit -s -m "…"` — `-s` is the DCO sign-off, never `--no-verify`; '
            f"the pre-commit hook formats and may refuse, read what it says. Before the PR: strict build + the "
            f"architecture suite, `/code-review`." + wip_note(n)
        )
    if stage == "commit":
        return (
            f"Cheap check first: `./dev.ps1 guards` runs the architecture guards that read source text in about 25 s (not the whole project, which is 2+ min — "
            f"docs/process/fast-architecture-guards.md says what it does not cover; run the project once before the PR). "
            f"Next: `git push -u origin HEAD` — never to main. Push EVERYTHING before the PR opens: auto-merge "
            f"is armed at open and a commit pushed afterwards can be stranded. Then `flowos issue finish {num}` "
            f"(pushes + opens the PR) or `flowos pr open --issue {num} --title … --body-file …`."
        )
    if stage == "push":
        return (
            f"Next: open the PR — `flowos pr open --issue {num} --title … --body-file …` (sections Summary / "
            f"Related Issues / Scope / Validation / Traceability / Notes; `Closes #N` only if the issue's "
            f"definition of done is complete). A UI diff also needs `Board:` and `Table:` lines. Before it: anything "
            f"found along the way — a bug, tech debt, a flaky test? In scope (do it here) or filed "
            f"(`flowos issue create`, or `gh issue create --repo DMykhalchenko/flowos-ops` for tooling): the PR "
            f"body's `## Found along the way` names each one, or says `none`."
        )
    return (
        "PR open. Do not poll: CI and review arrive in the chat watch; `flowos pr checks <PR>` once when it "
        "does. Merge with `flowos pr merge <PR>` (never `gh pr merge`) once CI is green and the review is in; "
        "review a peer's PR with `flowos pr review <PR> --approve|--comment|--request-changes`. Then /clear."
    )


def state_path(session_id: str) -> str:
    safe = re.sub(r"[^A-Za-z0-9_-]", "", session_id or "nosession")[:64] or "nosession"
    d = os.path.join(os.environ.get("TMPDIR", "/tmp"), "flowos-stage-hint")
    os.makedirs(d, exist_ok=True)
    return os.path.join(d, f"{safe}.json")


def claim(session_id: str, stage: str) -> bool:
    """True for exactly one caller per (session, stage): O_EXCL on a marker file."""
    try:
        fd = os.open(
            state_path(session_id) + f".{stage}", os.O_CREAT | os.O_EXCL | os.O_WRONLY
        )
        os.close(fd)
        return True
    except FileExistsError:
        return False
    except OSError:
        return True


def _response_text(payload: dict) -> str:
    r = payload.get("tool_response")
    if isinstance(r, dict):
        return " ".join(str(r.get(k) or "") for k in ("stdout", "stderr", "output"))
    return str(r or "")


def handle(payload: dict, state: dict):
    command = (payload.get("tool_input") or {}).get("command") or ""
    stage = stage_of(command)
    if stage is None:
        return None
    response = _response_text(payload)
    if "✗" in response or not _OK[stage].search(response):
        return None
    session = payload.get("session_id", "")
    seen = state.setdefault("seen", [])
    parts = []
    # Handlers for one command run in parallel (one `if` handler per command, and a compound command
    # matches several), so a read-then-write of the state file lets two of them both speak — measured live
    # on the first PR this hook saw. The marker is claimed atomically: whoever creates it speaks.
    if stage not in seen:
        seen.append(stage)
        if claim(session, stage):
            state["fired"] = int(state.get("fired", 0)) + 1
            parts.append(hint(stage, issue_number(command, payload.get("cwd") or "")))
    scout = scout_note(stage, command)
    if scout is not None and claim(session, scout[0]):
        parts.append(scout[1])
    if not parts:
        return None
    return {
        "hookSpecificOutput": {
            "hookEventName": "PostToolUse",
            "additionalContext": " ".join(parts),
        }
    }


_SCOUT_STARTED = re.compile(r'"subagent_type"\s*:\s*"layer-scout"')


def transcript_dir() -> str:
    return os.environ.get(
        "FLOWOS_STAGE_HINT_TRANSCRIPTS", os.path.expanduser("~/.claude/projects")
    )


def scouts_started(session: str) -> int:
    """`Agent` calls with `subagent_type: layer-scout` in this session's transcript. No hook sees that tool
    call (it would need a settings.json entry, a protected file), so it is read back from the transcript —
    the way `model-tier-suggest --report` reads `/model`. Matched line by line, never parsed whole."""
    root = transcript_dir()
    if not os.path.isdir(root):
        return 0
    n = 0
    for project in os.listdir(root):
        path = os.path.join(root, project, f"{session}.jsonl")
        if not os.path.isfile(path):
            continue
        try:
            with open(path, encoding="utf-8", errors="replace") as fh:
                n += sum(1 for line in fh if _SCOUT_STARTED.search(line))
        except OSError:
            continue
    return n


def scout_line(sessions: list) -> str:
    """Stacks opened (a claimed `scout:start`) and the scout reminders spoken, against scouts actually started.
    A scout started in a session that never declared a stack still counts as a start — the work happened, the
    reminder just was not what caused it — and is reported apart, so the hit rate is not flattered."""
    stacks = reminders = in_stack = elsewhere = 0
    for sid in sessions:
        base = state_path(sid)
        declared = os.path.exists(base + ".scout:start")
        layers = len(glob.glob(glob.escape(base) + ".scout:pr:*"))
        started = scouts_started(sid)
        if declared or layers:
            stacks += 1 if declared else 0
            reminders += layers + (1 if declared else 0)
            in_stack += started
        else:
            elsewhere += started
    return (
        f"layer-scout: stacks declared={stacks}, reminders spoken={reminders}, "
        f"scouts started in those sessions={in_stack}, in other sessions={elsewhere}"
    )


def report(session_id=None) -> str:
    d = os.path.join(os.environ.get("TMPDIR", "/tmp"), "flowos-stage-hint")
    if not os.path.isdir(d):
        return "stage-hint: no sessions recorded."
    counts = {s: 0 for s in STAGES}
    n = 0
    sessions = []
    for f in os.listdir(d):
        if session_id and f != f"{session_id}.json":
            continue
        try:
            st = json.load(open(os.path.join(d, f)))
        except Exception:
            continue
        n += 1
        sessions.append(f[: -len(".json")])
        for s in st.get("seen", []):
            counts[s] = counts.get(s, 0) + 1
    return (
        f"stage-hint: {n} session(s); fired per stage: "
        + ", ".join(f"{k}={v}" for k, v in counts.items())
        + "\n"
        + scout_line(sessions)
    )


def main(argv=None) -> int:
    argv = sys.argv[1:] if argv is None else argv
    if argv and argv[0] == "--report":
        print(report(argv[1] if len(argv) > 1 else None))
        return 0
    try:
        payload = json.loads(sys.stdin.read())
        path = state_path(payload.get("session_id", ""))
        try:
            state = json.load(open(path))
        except Exception:
            state = {}
        out = handle(payload, state)
        json.dump(state, open(path, "w"))
        if out:
            print(json.dumps(out, ensure_ascii=False))
    except Exception:
        return 0
    return 0


if __name__ == "__main__":
    sys.exit(main())
