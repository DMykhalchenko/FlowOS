#!/usr/bin/env python3
"""Probe — which turns reach `UserPromptSubmit` (flowos-ops#2886).

`core-guard --prompt` (a line `core-edit:ok` opens the protected core) and `handoff --prompt` (a line
`/pair-work` records pair mode) both trust that only a REAL user prompt reaches that event, never a
team-chat watch event, a background-task notification or another harness-injected turn. This hook is the
instrument that can answer «no»: it appends one JSON line per firing to `$TMPDIR/userprompt-probe.jsonl`
and prints nothing, so it never changes what the model sees.

Record per firing: time, the payload's keys, the session id, the prompt's length and sha256 prefix (NOT
its text), and two booleans — does a line start `core-edit:ok`, does a line start `/pair-work` — plus a
`tag` found in the prompt (`probe-tag:<word>`) so a case can be told apart. Use:

  1. add this file as a `UserPromptSubmit` command hook in `.claude/settings.local.json` (not committed);
  2. in ONE session deliver each case — a real user prompt (the control: the probe must record it, or it
     cannot say «no»), a chat message through `flowos msg watch` whose text carries the markers, a
     background-task completion notification;
  3. `python3 .claude/hooks/probe-userprompt-events.py --report` and compare with what was delivered.

Re-run it on a new Claude Code version: the invariant is a property of the harness, not of this repo.
"""

import hashlib
import json
import os
import re
import sys
import time
from pathlib import Path


def log_path():
    return Path(os.environ.get("TMPDIR", "/tmp")) / "userprompt-probe.jsonl"


def record(payload):
    prompt = payload.get("prompt")
    text = prompt if isinstance(prompt, str) else ""
    tag = re.search(r"probe-tag:(\w+)", text)
    row = {
        "at": int(time.time()),
        "keys": sorted(payload.keys()),
        "session": str(payload.get("session_id") or "")[:8],
        "len": len(text),
        "sha": hashlib.sha256(text.encode("utf-8")).hexdigest()[:10],
        "core_edit_line": bool(
            re.search(r"^[ \t]*core-edit[ \t]*:[ \t]*ok", text, re.M | re.I)
        ),
        "pair_work_line": bool(re.search(r"^\s*/pair-work\b", text)),
        "tag": tag.group(1) if tag else "",
        # what could tell a harness-injected turn from a typed one (no prompt text is stored)
        "starts_lt": text.lstrip().startswith("<"),
        "starts_bracket": text.lstrip().startswith("["),
        "has_task_notification": "<task-notification" in text,
        "has_system_notification": "SYSTEM NOTIFICATION" in text,
        "has_system_reminder": "<system-reminder" in text,
        "prompt_id_shape": re.sub(
            r"[0-9a-f]", "x", str(payload.get("prompt_id") or "")
        )[:40],
        "prompt_id_len": len(str(payload.get("prompt_id") or "")),
    }
    with open(log_path(), "a", encoding="utf-8") as fh:
        fh.write(json.dumps(row) + "\n")


def report():
    path = log_path()
    if not path.exists():
        print(
            "probe: nothing recorded — the hook has not fired (is it wired, and is the settings file read?)"
        )
        return 0
    for line in path.read_text(encoding="utf-8").splitlines():
        row = json.loads(line)
        print(
            f"{time.strftime('%H:%M:%S', time.localtime(row['at']))} tag={row['tag'] or '-':<10} "
            f"len={row['len']:<5} core-edit-line={row['core_edit_line']!s:<5} "
            f"pair-work-line={row['pair_work_line']!s:<5} session={row['session']} "
            f"lt={row.get('starts_lt')} notif={row.get('has_task_notification')} "
            f"sysnotif={row.get('has_system_notification')} pid={row.get('prompt_id_shape')}"
        )
    return 0


def main():
    if len(sys.argv) > 1 and sys.argv[1] == "--report":
        return report()
    try:
        payload = json.load(sys.stdin)
        if isinstance(payload, dict):
            record(payload)
    except Exception:
        pass
    return 0


if __name__ == "__main__":
    sys.exit(main())
