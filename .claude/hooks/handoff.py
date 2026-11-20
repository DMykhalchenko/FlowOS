#!/usr/bin/env python3
"""Hand-off — what a cleared context needs to carry on (flowos-ops#2873).

`/clear` is a USER command: an agent cannot clear its own context and no hook can do it. What a hook
can do is prepare the next context and remind, so that a clear costs a sentence and not the work in
flight. Modes, one file:

  write         The agent, before the owner clears: `python3 .claude/hooks/handoff.py write --next
                "<one line>" [--pair <partner>] [--note "<line>"]…`. Stores the continuation — work
                context (branch, dirty files, last commits, the branch's PR) plus what the agent says —
                under `$TMPDIR/flowos-handoff/<project>.md`.
  --inject      SessionStart with matcher `clear|compact`. Injects as `additionalContext`: the pair-work
                prompt when the hand-off says pair mode was on, and the hand-off itself when it is
                younger than a day. CONSUMED once — a later clear never replays a stale continuation. A
                missing or stale hand-off injects nothing of its own; the usual bootstrap banner (a
                separate handler on the same event) is what such a clear gets.
  --nudge       PostToolUse(Bash). When the status line has reported the context at or above
                FLOWOS_HANDOFF_PCT (default 70), ONCE per session: write the hand-off now and ask the
                owner to /clear. The percentage comes from `statusline.py`, which writes it to
                `$TMPDIR/flowos-context/<session>.json`; the hook payload carries none.
  --report      Hand-offs written / injected / ignored as stale, nudges raised.

The memory-revision rule (owner, 2026-11-20, «правило 150 строк», docs/process/memory-hygiene.md) rides on
the same two moments: `write` is the before-/clear moment and always prints the revision procedure, and
`--nudge` raises it once per session when `MEMORY.md` has reached FLOWOS_MEMORY_LINES (default 150) lines.

Whether the next task then started WITHOUT a question is not something a hook can see; the report says
so and does not guess. State and event log: `$TMPDIR/flowos-handoff/`. Fail-open throughout.
"""

import json
import os
import re
import subprocess
import sys
import time
from pathlib import Path

MAX_AGE_SECONDS = 24 * 3600
DEFAULT_PCT = 70
DEFAULT_MEMORY_LINES = 150
SKILL = Path(__file__).resolve().parents[1] / "skills" / "pair-work" / "SKILL.md"


def base_dir():
    return Path(os.environ.get("TMPDIR", "/tmp"))


def handoff_dir():
    return base_dir() / "flowos-handoff"


def project_slug():
    root = os.environ.get("CLAUDE_PROJECT_DIR") or os.getcwd()
    return (
        re.sub(r"[^A-Za-z0-9_.-]", "_", os.path.abspath(root).strip("/")) or "project"
    )


def memory_file():
    """The project's MEMORY.md (Claude Code keys the directory by the project path), or None."""
    override = os.environ.get("FLOWOS_MEMORY_DIR")
    if override:
        return Path(override) / "MEMORY.md"
    root = os.environ.get("CLAUDE_PROJECT_DIR") or os.getcwd()
    slug = os.path.abspath(root).replace("/", "-")
    return Path.home() / ".claude" / "projects" / slug / "memory" / "MEMORY.md"


def memory_lines():
    try:
        return len(memory_file().read_text(encoding="utf-8").splitlines())
    except (OSError, AttributeError):
        return None


REVISION = (
    "Memory revision (docs/process/memory-hygiene.md): 1) take the closed tickets out of MEMORY.md; "
    "2) whatever was confirmed more than once moves to `.claude/rules/learned-patterns.md` (entry contract in "
    "its header) and leaves memory; 3) whatever is stale is deleted; 4) MEMORY.md stays a clean snapshot of "
    "the current sprint, 80–100 lines, fresh findings as one-line pointers under `## Recent Findings`."
)


def handoff_path():
    return handoff_dir() / f"{project_slug()}.md"


def log(event, **extra):
    try:
        d = handoff_dir()
        d.mkdir(parents=True, exist_ok=True)
        row = {"at": int(time.time()), "event": event, **extra}
        with open(d / "events.jsonl", "a", encoding="utf-8") as fh:
            fh.write(json.dumps(row) + "\n")
    except OSError:
        pass


def _git(*args):
    try:
        out = subprocess.run(
            ["git", *args], capture_output=True, text=True, timeout=5, check=True
        )
        return out.stdout.strip()
    except Exception:
        return ""


def _pr_of_branch(branch):
    if not branch:
        return ""
    try:
        out = subprocess.run(
            [
                "gh",
                "pr",
                "view",
                branch,
                "--json",
                "number,state,url",
                "--jq",
                '"#\\(.number) \\(.state) \\(.url)"',
            ],
            capture_output=True,
            text=True,
            timeout=8,
        )
        return out.stdout.strip() if out.returncode == 0 else ""
    except Exception:
        return ""


def write_main(argv):
    nxt, pair, notes = "", "", []
    i = 0
    while i < len(argv):
        a = argv[i]
        if a in ("--next", "--pair", "--note") and i + 1 < len(argv):
            v = argv[i + 1]
            if a == "--next":
                nxt = v
            elif a == "--pair":
                pair = v
            else:
                notes.append(v)
            i += 2
        else:
            i += 1
    if not nxt.strip():
        sys.stderr.write(
            'handoff write: --next "<the next step, one line>" is required\n'
        )
        return 2
    branch = _git("branch", "--show-current")
    dirty = _git("status", "--short")
    commits = _git("log", "--format=%h %s", "-3")
    pr = _pr_of_branch(branch)
    lines = [
        "---",
        f"written_at: {int(time.time())}",
        f"pair: {pair}",
        "---",
        "Hand-off written before a /clear (flowos-ops#2873). Continue from here; do not start another task.",
        "",
        f"- branch: {branch or '(detached)'}",
        f"- PR: {pr or 'none found for this branch'}",
        f"- uncommitted: {len(dirty.splitlines())} file(s)"
        + (f"\n```\n{dirty[:600]}\n```" if dirty else ""),
        f"- last commits:\n```\n{commits}\n```" if commits else "- last commits: none",
        f"- NEXT: {nxt.strip()}",
    ] + [f"- note: {n}" for n in notes]
    d = handoff_dir()
    d.mkdir(parents=True, exist_ok=True)
    handoff_path().write_text("\n".join(lines) + "\n", encoding="utf-8")
    log("written", pair=bool(pair))
    print(f"hand-off written: {handoff_path()}")
    lines_now = memory_lines()
    print(
        f"Before the /clear: {REVISION}"
        + (f" MEMORY.md has {lines_now} lines now." if lines_now is not None else "")
    )
    return 0


def read_handoff():
    """(text, pair, age_seconds) of the stored hand-off, or None."""
    path = handoff_path()
    try:
        raw = path.read_text(encoding="utf-8")
    except OSError:
        return None
    meta = re.match(r"^---\n(.*?)\n---\n(.*)$", raw, re.S)
    if not meta:
        return None
    fields = dict(
        line.split(": ", 1) for line in meta.group(1).splitlines() if ": " in line
    )
    try:
        age = time.time() - float(fields.get("written_at", "0"))
    except ValueError:
        return None
    return meta.group(2).strip(), fields.get("pair", "").strip(), age


def pair_prompt(partner):
    try:
        body = SKILL.read_text(encoding="utf-8")
        body = re.sub(r"^---\n.*?\n---\n", "", body, count=1, flags=re.S).strip()
    except OSError:
        body = (
            "Pair mode was on. Start in this order: `flowos status`, the `flowos msg watch --takeover` "
            "Monitor, this hand-off, your own in_progress issues, only then `flowos plan next`. "
            "See docs/process/pair-mode.md."
        )
    who = f" Partner: {partner}." if partner else ""
    return f"Pair mode was on before the clear.{who} The /pair-work prompt:\n\n{body}"


def inject_main(payload):
    if payload.get("source") not in ("clear", "compact"):
        return 0
    found = read_handoff()
    if found is None:
        log("inject", used=False, why="none")
        return 0
    text, pair, age = found
    if age > MAX_AGE_SECONDS:
        log("inject", used=False, why="stale", age=int(age))
        return 0
    parts = []
    if pair:
        parts.append(pair_prompt(pair if pair != "yes" else ""))
    parts.append(text)
    try:
        handoff_path().unlink()
    except OSError:
        pass
    log("inject", used=True, pair=bool(pair), age=int(age))
    sys.stdout.write(
        json.dumps(
            {
                "hookSpecificOutput": {
                    "hookEventName": "SessionStart",
                    "additionalContext": "\n\n".join(parts),
                }
            }
        )
    )
    return 0


def _once(session, kind):
    marker = handoff_dir() / f"nudged-{kind}-{session}"
    if marker.exists():
        return False
    try:
        handoff_dir().mkdir(parents=True, exist_ok=True)
        marker.write_text(str(int(time.time())), encoding="utf-8")
    except OSError:
        return False
    return True


def _emit(text):
    sys.stdout.write(
        json.dumps(
            {
                "hookSpecificOutput": {
                    "hookEventName": "PostToolUse",
                    "additionalContext": text,
                }
            }
        )
    )


def _env_number(name, default):
    try:
        return float(os.environ.get(name, default))
    except ValueError:
        return default


def nudge_main(payload):
    session = re.sub(r"[^A-Za-z0-9_.-]", "_", str(payload.get("session_id") or ""))
    if not session:
        return 0
    parts = []
    try:
        pct = float(
            json.loads(
                (base_dir() / "flowos-context" / f"{session}.json").read_text(
                    encoding="utf-8"
                )
            ).get("pct", 0)
        )
    except (OSError, ValueError, TypeError):
        pct = 0.0
    if pct >= _env_number("FLOWOS_HANDOFF_PCT", DEFAULT_PCT) and _once(
        session, "context"
    ):
        log("nudge", kind="context", pct=int(pct))
        parts.append(
            f"🧹 Context is at {int(pct)}% — every further turn re-reads all of it. Write the "
            'hand-off now: `python3 .claude/hooks/handoff.py write --next "<one line>" [--pair <partner>]`, '
            "then ask the owner to run /clear — you cannot clear your own context. The next context starts "
            "with that hand-off (and the pair prompt)."
        )
    lines_now = memory_lines()
    limit = int(_env_number("FLOWOS_MEMORY_LINES", DEFAULT_MEMORY_LINES))
    if lines_now is not None and lines_now >= limit:
        if _once(session, "memory"):
            log("nudge", kind="memory", lines=lines_now)
            parts.append(
                f"🗂 MEMORY.md has {lines_now} lines (the rule is {limit}). {REVISION}"
            )
    if parts:
        _emit("\n\n".join(parts))
    return 0


def report():
    path = handoff_dir() / "events.jsonl"
    if not path.exists():
        print("handoff: no events logged yet.")
        return 0
    rows = []
    for line in path.read_text(encoding="utf-8").splitlines():
        try:
            rows.append(json.loads(line))
        except ValueError:
            pass
    inj = [r for r in rows if r["event"] == "inject"]
    print(f"hand-offs written: {sum(1 for r in rows if r['event'] == 'written')}")
    print(
        f"clears/compactions seen: {len(inj)}  carried a continuation: {sum(1 for r in inj if r.get('used'))}"
    )
    print(
        f"  ignored as stale: {sum(1 for r in inj if r.get('why') == 'stale')}  no hand-off: {sum(1 for r in inj if r.get('why') == 'none')}"
    )
    nudges = [r for r in rows if r["event"] == "nudge"]
    print(
        f"nudges raised: context {sum(1 for r in nudges if r.get('kind', 'context') == 'context')}, "
        f"memory revision {sum(1 for r in nudges if r.get('kind') == 'memory')}"
    )
    print(
        "started the next task without a question: not measurable from a hook — read the transcripts."
    )
    return 0


def main(argv=None):
    argv = argv if argv is not None else sys.argv
    mode = argv[1] if len(argv) > 1 else ""
    if mode == "write":
        return write_main(argv[2:])
    if mode == "--report":
        return report()
    try:
        payload = json.load(sys.stdin)
    except Exception:
        return 0
    if not isinstance(payload, dict):
        return 0
    return {"--inject": inject_main, "--nudge": nudge_main}.get(mode, lambda p: 0)(
        payload
    )


if __name__ == "__main__":
    try:
        sys.exit(main())
    except SystemExit:
        raise
    except BaseException:
        sys.exit(0)
