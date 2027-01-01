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
              (`sed -i`, `tee`, a redirect, `cp`/`mv` INTO a core file, a python/PowerShell write),
              and a multi-line script given to an interpreter that names a core file and writes a
              target the text does not settle (flowos-ops#3500).
              Heuristic, stated as one: a path assembled at run time is not seen, nor is a script
              run from a file.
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
        "OWNER asked for this edit, they TYPE a line `core-edit:ok` in their message and it opens for "
        "this session; an answer on a question card opens nothing (flowos-ops#3500). "
        f"Genuine exception: {OVERRIDE_ENV}=1 (logged)."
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


# A script handed to an interpreter (flowos-ops#3500): it names the file on one line and writes it on another,
# so the per-segment scan below does not see it. A script run from a file is still not read.
_RUNNER = r"\b(?:python[\d.]*|node|perl|ruby|pwsh|powershell)\b"
_HEREDOC = re.compile(
    r"^(?P<opener>[^\n]*?<<-?[ \t]*(?P<q>['\"]?)(?P<tag>\w+)(?P=q)[^\n]*)\n"
    r"(?P<body>.*?)^[ \t]*(?P=tag)[ \t]*$",
    re.M | re.S,
)
_INLINE = re.compile(
    _RUNNER + r"[^\n|;&]*?\s-(?:c|e|Command)\s+(?P<q>['\"])"
    r"(?P<body>(?:\\.|(?!(?P=q)).)*)(?P=q)",
    re.S,
)
_ARG = r"[^,()\n]+(?:\([^()\n]*\))?"
_OPEN_MODE = r"(?:mode\s*=\s*)?['\"](?:w|a|x|r\+)"
_SCRIPT_WRITE = re.compile(
    rf"(?P<pathopen>[\w.]+|Path\([^()\n]*\))\.open\(\s*{_OPEN_MODE}"
    rf"|\bopen\(\s*(?P<open>{_ARG})\s*,\s*{_OPEN_MODE}"
    r"|(?P<path>[\w.]+|Path\([^()\n]*\))\s*\.\s*write_(?:text|bytes)\("
    rf"|\bwriteFile(?:Sync)?\(\s*(?P<js>{_ARG})\s*,"
    rf"|\b(?:shutil\.(?:copy\w*|move)|os\.(?:replace|rename))\(\s*{_ARG}\s*,\s*(?P<dst>{_ARG})\s*\)"
)
_LITERAL = re.compile(
    r"""(?:(?:pathlib\.)?Path\(\s*)?r?(?:'([^'\n]*)'|"([^"\n]*)")\s*\)?"""
)
_LAST_PART = re.compile(
    r"""(?:\+|os\.path\.join\([^()]*,)\s*['"]([^'"\n]+)['"]\s*\)?$"""
)
_QUOTED = re.compile(r"""(['"])([^'"\n]+)\1""")


def script_bodies(command):
    """The text of each script an interpreter is given: a heredoc, or the argument of `-c` / `-e`."""
    for m in _HEREDOC.finditer(command):
        if re.search(_RUNNER, m.group("opener")):
            yield m.group("body")
    for m in _INLINE.finditer(command):
        yield m.group("body")


def literal_values(expr, body):
    """The strings a write target can be, or None when the text does not say."""
    expr = expr.strip()
    literal = _LITERAL.fullmatch(expr)
    if literal:
        return [literal.group(1) or literal.group(2) or ""]
    wrapped = re.fullmatch(r"(?:pathlib\.)?Path\(\s*(\w+)\s*\)", expr)
    name = wrapped.group(1) if wrapped else expr
    if not re.fullmatch(r"[A-Za-z_]\w*", name):
        return None
    assigned = re.findall(
        rf"(?:^|;)[ \t]*(?:(?:const|let|var)[ \t]+)?{name}[ \t]*=(?!=)[ \t]*([^;\n]+)",
        body,
        re.M,
    )
    literals = [_LITERAL.fullmatch(value.strip()) for value in assigned]
    if not literals or not all(literals):
        return None
    return [m.group(1) or m.group(2) or "" for m in literals]


def script_write_targets(body, root, cwd):
    """Core files a script writes: a literal target, or an unknown one when the script names a core file."""
    named = [
        m.group(2)
        for m in _QUOTED.finditer(body)
        if _PATHLIKE.fullmatch(m.group(2)) and is_core(m.group(2), root, cwd)
    ]
    targets = []
    for write in _SCRIPT_WRITE.finditer(body):
        expr = next(g for g in write.groupdict().values() if g is not None)
        values = literal_values(expr, body)
        if values is None:
            # `x + '/end'` or `join(x, 'end')`: only a named file with that ending can be the target.
            end = _LAST_PART.search(expr)
            last = end.group(1).rsplit("/", 1)[-1] if end else ""
            targets += [t for t in named if t.endswith(last)]
        else:
            targets += [v for v in values if is_core(v, root, cwd)]
    return targets


def bash_write_targets(command, root, cwd=None):
    """Core files a Bash command writes by a literal path (heuristic, see the module docstring)."""
    cwd = effective_cwd(command, cwd or root)
    targets = []
    for body in script_bodies(command):
        targets += [
            t for t in script_write_targets(body, root, cwd) if t not in targets
        ]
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
