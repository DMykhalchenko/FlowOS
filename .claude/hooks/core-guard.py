#!/usr/bin/env python3
"""Core guard — the instruction core is edited on the owner's word, the living layer on the agent's (flowos-ops#2875).

The protected core is `AGENTS.md`, `CLAUDE.md`, `.claude/skills/**`, `.claude/agents/**`,
`.claude/settings.json`, every file under `.claude/hooks/`, `.claude/settings.local.json` and `.mcp.json`
(flowos-ops#3063 — a hook that is not guarded can be edited into a hook that guards nothing, and the other
two files change what a session may run and connect to). `.claude/rules/**` stays open on purpose. What an agent learns while working goes into `.claude/rules/learned-gotchas.md`
(and topic files beside it) instead, which the owner reviews and promotes. Three modes, one file:

  (default)   PreToolUse(Edit|Write|NotebookEdit). A core file is refused unless the OWNER's message
              granted the edit; the refusal names the living file to write to instead.
  --bash-gate PreToolUse(Bash). The same verdict for a write through Bash by a literal path
              (`sed -i`, `tee`, a redirect, `cp`/`mv` INTO a core file, a python/PowerShell write).
              Heuristic, stated as one: a path assembled at run time is not seen.
  --prompt    UserPromptSubmit. The grant: a user prompt with a line starting `core-edit:ok` (a
              quoted or mid-sentence mention does not count; a harness notification turn, which also
              reaches this event, never counts) opens the core
              for this session (4 hours), `core-edit:off` closes it. Only the user's own message
              reaches this event, so an agent cannot grant itself the edit the way it could set an
              environment variable.

Override for a genuine exception: a leading `FLOWOS_CORE_GUARD_OFF=1` on the Bash command or in the
environment — logged to `override.log` beside the state, like the other guards. Fail-open throughout.
State: `$TMPDIR/flowos-core-guard/<session>.json`, never the repo.
"""

import json
import os
import re
import sys
import time

HOOK_NAME = "flowos-core-guard"
OVERRIDE_ENV = "FLOWOS_CORE_GUARD_OFF"
GRANT_SECONDS = 4 * 3600
LIVING_FILE = ".claude/rules/learned-gotchas.md"

CORE_FILES = (
    "AGENTS.md",
    "CLAUDE.md",
    ".claude/settings.json",
    ".claude/settings.local.json",
    ".mcp.json",
)
CORE_DIRS = (".claude/skills/", ".claude/agents/", ".claude/hooks/")

_GRANT = re.compile(
    r"^[ \t]*core-edit[ \t]*:[ \t]*(ok|yes|allow)(?![\w-])", re.I | re.M
)
_REVOKE = re.compile(
    r"^[ \t]*core-edit[ \t]*:[ \t]*(off|no|deny)(?![\w-])", re.I | re.M
)

_WRITE_ANYWHERE = re.compile(
    r"\bsed\b[^|;&\n]*\s-[A-Za-z]*i|\bperl\b[^|;&\n]*\s-[A-Za-z]*i|\btee\b"
    r"|\.write_text\(|\.write_bytes\(|\.write\(|open\([^)]*['\"](?:w|a|x|r\+)b?['\"]|\bwriteFile(?:Sync)?\b"
    r"|\bSet-Content\b|\bOut-File\b|\bAdd-Content\b|\bgit\s+(?:checkout|restore)\b[^|;&\n]*--"
)
_COPY = re.compile(r"\b(?:cp|mv|install|rsync)\b")
_REDIRECT_TO = re.compile(r"(?<![0-9&])>>?\s*['\"]?([^\s'\"`;|&<>()]+)")
_PATHLIKE = re.compile(
    r"""(?<![\w./-])((?:[\w./~-]*/)?(?:AGENTS\.md|CLAUDE\.md|\.mcp\.json|\.claude/(?:settings(?:\.local)?\.json|(?:hooks|skills|agents)/[^\s'"`;|&<>()]+)))(?![\w.-])"""
)


def state_path(session):
    base = os.environ.get("TMPDIR", "/tmp")
    safe = re.sub(r"[^A-Za-z0-9_.-]", "_", session or "unknown")
    return os.path.join(base, HOOK_NAME, f"{safe}.json")


def log_override(what):
    try:
        d = os.path.join(os.environ.get("TMPDIR", "/tmp"), HOOK_NAME)
        os.makedirs(d, exist_ok=True)
        with open(os.path.join(d, "override.log"), "a", encoding="utf-8") as fh:
            fh.write(f"{what}\n")
    except OSError:
        pass


def is_core(path, root, base=None):
    """True when `path` is a protected core file; a relative one is read against `base` (default `root`)."""
    if not path:
        return False
    p = os.path.normpath(os.path.join(base or root, os.path.expanduser(path)))
    rel = os.path.relpath(p, root).replace(os.sep, "/")
    if rel.startswith("../") or rel == "..":
        return False
    return rel in CORE_FILES or any(rel.startswith(d) for d in CORE_DIRS)


def granted(session, now=None):
    try:
        with open(state_path(session), encoding="utf-8") as fh:
            at = float(json.load(fh).get("granted_at", 0))
    except (OSError, ValueError, TypeError):
        return False
    return (now or time.time()) - at < GRANT_SECONDS


def refusal(path):
    return (
        f"core-guard: {path} is part of the protected instruction core (AGENTS.md, CLAUDE.md, "
        ".claude/skills/**, .claude/agents/**, .claude/hooks/**, .claude/settings.json, .claude/settings.local.json, .mcp.json) — an agent does not edit it "
        f"on its own (flowos-ops#2875). Write what you learned to {LIVING_FILE} instead "
        "(symptom, cause, the check that proves it, date, who found it); a process or tooling gap "
        "goes to a flowos-ops issue. The owner promotes the best entries into the core. If the "
        "OWNER asked for this edit, they say `core-edit:ok` in their message and it opens for this "
        f"session. Genuine exception: {OVERRIDE_ENV}=1 (logged)."
    )


def overridden(command=None):
    if os.environ.get(OVERRIDE_ENV) == "1":
        return True
    return bool(command) and bool(re.match(rf"^\s*{OVERRIDE_ENV}=1\s", command))


def edit_main(payload, root):
    ti = payload.get("tool_input") or {}
    fp = ti.get("file_path") or ti.get("notebook_path") or ""
    if not is_core(fp, root):
        return 0
    if granted(str(payload.get("session_id") or "")):
        return 0
    if overridden():
        log_override(f"edit {fp}")
        return 0
    sys.stderr.write(
        refusal(
            os.path.relpath(os.path.join(root, fp), root)
            if not os.path.isabs(fp)
            else os.path.relpath(fp, root)
        )
        + "\n"
    )
    return 2


_CD = re.compile(r"(?:^|&&|;|\n)\s*cd\s+(?:--\s+)?(['\"]?)([^\s'\"&;|]+)\1")


def effective_cwd(command, cwd):
    """The directory the write runs in: the payload's cwd, moved by each `cd <dir>` of the command."""
    for m in _CD.finditer(command):
        cwd = os.path.normpath(os.path.join(cwd, os.path.expanduser(m.group(2))))
    return cwd


def bash_write_targets(command, root, cwd=None):
    """Core files a Bash command writes by a literal path (heuristic, see the module docstring)."""
    cwd = effective_cwd(command, cwd or root)
    targets = []
    redirected = {m.group(1) for m in _REDIRECT_TO.finditer(command)}
    writes = bool(_WRITE_ANYWHERE.search(command))
    for segment in re.split(r"&&|\|\||;|\n", command):
        copy_last = None
        if _COPY.search(segment):
            tokens = [t.strip("'\"") for t in segment.split() if not t.startswith("-")]
            copy_last = tokens[-1] if tokens else None
        for m in _PATHLIKE.finditer(segment):
            path = m.group(1)
            hit = (
                (writes and _WRITE_ANYWHERE.search(segment) is not None)
                or path in redirected
                or (copy_last is not None and path == copy_last)
            )
            if hit and is_core(path, root, cwd) and path not in targets:
                targets.append(path)
    return targets


def bash_main(payload, root):
    command = (payload.get("tool_input") or {}).get("command")
    if not isinstance(command, str):
        return 0
    targets = bash_write_targets(command, root, str(payload.get("cwd") or root))
    if not targets:
        return 0
    if granted(str(payload.get("session_id") or "")):
        return 0
    if overridden(command):
        log_override(f"bash {command[:80]}")
        return 0
    sys.stderr.write(
        refusal(targets[0]) + " (a write through Bash is gated like an Edit)\n"
    )
    return 2


def harness_turn(text):
    """True for a prompt that wears the harness wrapper (a Monitor or background-task notification), and also
    when the shared list cannot be loaded: a prompt that cannot be judged is never a grant (flowos-ops#2886)."""
    try:
        sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
        from harness_turn import is_harness_turn

        return is_harness_turn(text)
    except Exception:
        return True


def prompt_main(payload):
    text = payload.get("prompt")
    if not isinstance(text, str) or harness_turn(text):
        return 0
    session = str(payload.get("session_id") or "")
    path = state_path(session)
    try:
        if _REVOKE.search(text):
            if os.path.exists(path):
                os.remove(path)
        elif _GRANT.search(text):
            os.makedirs(os.path.dirname(path), exist_ok=True)
            with open(path, "w", encoding="utf-8") as fh:
                json.dump({"granted_at": time.time()}, fh)
    except OSError:
        pass
    return 0


def main(argv=None):
    argv = argv if argv is not None else sys.argv
    try:
        payload = json.load(sys.stdin)
    except Exception:
        return 0
    if not isinstance(payload, dict):
        return 0
    root = os.environ.get("CLAUDE_PROJECT_DIR", ".")
    mode = argv[1] if len(argv) > 1 else ""
    if mode == "--prompt":
        return prompt_main(payload)
    if mode == "--bash-gate":
        return bash_main(payload, root)
    return edit_main(payload, root)


if __name__ == "__main__":
    try:
        sys.exit(main())
    except SystemExit:
        raise
    except BaseException:
        sys.exit(0)
