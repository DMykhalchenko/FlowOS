#!/usr/bin/env python3
"""ConfigChange — a settings or skills file changed DURING the session (flowos-ops#3063).

An edit made through a tool is seen by `core-guard`. An edit made out of band — the owner's editor, a script, a
`git checkout` of another branch, a plugin — was invisible: a hook could be removed from `.claude/settings.json` in
the middle of a session and nothing said so. Claude Code fires `ConfigChange` for that, with a `source`
(`user_settings`, `project_settings`, `local_settings`, `policy_settings`, `skills`) and the `file_path`. The pattern
is `config-watch` of karanb192/claude-code-hooks (MIT), ported; the Node plugin is not installed.

  warn   (default)  log the change and surface one line to the user. Never blocks.
  block             `FLOWOS_CONFIG_WATCH=block`: refuse the change (exit 2, reason on stderr) — except a change to
                    `policy_settings` (Claude Code does not let a hook block those), and any change while the
                    owner's `core-edit:ok` is open for this session (core-guard's own grant: the owner asked).

Log: `$TMPDIR/flowos-config-watch/log.jsonl`, one row per change: time, 8 characters of the session, source and
file name — never a file's contents. `--report` counts them by source. Fail-open throughout.
"""

import importlib.util
import json
import os
import sys
import time

HOOK_NAME = "flowos-config-watch"
SWITCH = "FLOWOS_CONFIG_WATCH"
UNBLOCKABLE = {"policy_settings"}


def log_dir():
    return os.path.join(os.environ.get("TMPDIR", "/tmp"), "flowos-config-watch")


def log_row(row):
    try:
        os.makedirs(log_dir(), exist_ok=True)
        with open(os.path.join(log_dir(), "log.jsonl"), "a", encoding="utf-8") as fh:
            fh.write(json.dumps(row, ensure_ascii=False) + "\n")
    except OSError:
        pass


def core_edit_open(session):
    """core-guard's grant, read through core-guard itself so there is one definition of «the owner opened the core»."""
    try:
        path = os.path.join(os.path.dirname(os.path.abspath(__file__)), "core-guard.py")
        spec = importlib.util.spec_from_file_location("core_guard", path)
        module = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(module)
        return bool(module.granted(session))
    except Exception:
        return False


def decide(payload, mode):
    """(exit_code, stderr_text, user_message) for one ConfigChange payload."""
    source = str(payload.get("source") or "unknown")
    file_path = str(payload.get("file_path") or "")
    name = os.path.basename(file_path) or source
    session = str(payload.get("session_id") or "")
    blocking = (
        mode == "block" and source not in UNBLOCKABLE and not core_edit_open(session)
    )
    log_row(
        {
            "at": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
            "session": session[:8],
            "source": source,
            "file": name,
            "blocked": blocking,
        }
    )
    if blocking:
        return (
            2,
            f"config-watch: {source} ({name}) changed during the session and {SWITCH}=block refuses it. "
            "If the owner made this change, they say `core-edit:ok` and it passes for the session.",
            "",
        )
    return (
        0,
        "",
        f"config-watch: {source} ({name}) changed during this session"
        + (
            " — the permission, hook and plugin lists may now differ from what the session started with."
            if source != "skills"
            else "."
        ),
    )


def report():
    path = os.path.join(log_dir(), "log.jsonl")
    counts = {}
    blocked = 0
    try:
        with open(path, encoding="utf-8") as fh:
            for line in fh:
                try:
                    row = json.loads(line)
                except ValueError:
                    continue
                counts[row.get("source", "?")] = (
                    counts.get(row.get("source", "?"), 0) + 1
                )
                blocked += 1 if row.get("blocked") else 0
    except OSError:
        return "config-watch: no changes recorded."
    return (
        "config-watch: "
        + ", ".join(f"{k}={v}" for k, v in sorted(counts.items()))
        + f"; blocked={blocked}"
    )


def main(argv=None):
    argv = argv if argv is not None else sys.argv
    if len(argv) > 1 and argv[1] == "--report":
        print(report())
        return 0
    try:
        payload = json.load(sys.stdin)
    except Exception:
        return 0
    if not isinstance(payload, dict):
        return 0
    mode = "block" if os.environ.get(SWITCH, "").strip().lower() == "block" else "warn"
    code, err, message = decide(payload, mode)
    if err:
        sys.stderr.write(err + "\n")
    if message:
        print(json.dumps({"systemMessage": message}, ensure_ascii=False))
    return code


if __name__ == "__main__":
    try:
        sys.exit(main())
    except SystemExit:
        raise
    except BaseException:
        sys.exit(0)
