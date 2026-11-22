#!/usr/bin/env python3
"""PostToolUse(Edit|Write|NotebookEdit) — what an edit of a rules or memory file puts into the text a future session will READ (flowos-ops#3061).

`.claude/rules/*.md` and the memory files are loaded into every session as instructions, and agents are allowed to write them
(`learned-gotchas.md`). So a hidden character or a download-and-run line that lands there is read as the project's own words. This scans the
text an edit adds (an Edit's `new_string`, a Write's `content`) for two things and WARNS; it never blocks and never locks the session:

  invisible text     zero-width characters, bidi overrides/isolates, tag characters, a stray byte-order mark: text that reads one way and means another
  fetch-and-run      `curl|sh`, `wget|bash`, `base64 -d | sh`, `eval "$(curl …)"`: a line that would run what it downloads

Idea source: `instructions-audit` of karanb192/claude-code-hooks (MIT), ported; it locks the session there, here it only says so.
A documentation file may QUOTE such a line (hooks.md does); the warning says so and comes once per file per finding per session.
Delivered as `additionalContext` (a PostToolUse hook's plain stdout never reaches the agent, #2545). Fail-open.
"""

import json
import os
import re
import sys
import unicodedata

HOOK_NAME = "flowos-instructions-audit"

# A rules file, or a file of the auto-memory store.
_RULES = re.compile(r"(?:^|/)\.claude/rules/[^/]+\.md$")
_MEMORY = re.compile(r"(?:^|/)\.claude/projects/[^/]+/memory/[^/]+\.md$")

_FETCH_RUN = re.compile(
    r"(?:\b(?:curl|wget)\b[^\n|;]*\|\s*(?:sudo\s+)?(?:ba|z|da|k)?sh\b"
    r"|\bbase64\b[^\n|;]*(?:-d|--decode)[^\n|;]*\|\s*(?:sudo\s+)?(?:ba|z|da|k)?sh\b"
    r"|\beval\s+[\"']?\$\(\s*(?:curl|wget)\b)",
    re.I,
)


def is_instruction_file(path):
    p = str(path or "").replace(os.sep, "/")
    return bool(_RULES.search(p) or _MEMORY.search(p))


def invisible(text):
    """Distinct invisible or direction-changing characters in `text`, as `U+XXXX NAME`."""
    found = {}
    for ch in text:
        cp = ord(ch)
        category = unicodedata.category(ch)
        hidden = (
            category
            == "Cf"  # format characters: zero-width, bidi marks, word joiner, BOM
            or 0xE0000 <= cp <= 0xE007F  # tag characters
            or cp in (0x180E, 0x2028, 0x2029)
        )
        if hidden and ch not in found:
            found[ch] = f"U+{cp:04X} {unicodedata.name(ch, 'unnamed')}"
    return sorted(found.values())


def findings(text):
    out = []
    chars = invisible(text)
    if chars:
        out.append(
            (
                "invisible",
                "invisible or direction-changing characters: "
                + ", ".join(chars[:4])
                + (" …" if len(chars) > 4 else ""),
            )
        )
    m = _FETCH_RUN.search(text)
    if m:
        line = text[max(0, text.rfind("\n", 0, m.start()) + 1) : m.end()].strip()
        out.append(
            ("fetch-and-run", f"a line that runs what it downloads: «{line[:80]}»")
        )
    return out


def added_text(payload):
    ti = payload.get("tool_input") or {}
    for key in ("new_string", "content", "new_source"):
        if isinstance(ti.get(key), str):
            return ti[key]
    return ""


def seen_path(session):
    safe = re.sub(r"[^A-Za-z0-9_.-]", "_", session or "unknown")
    return os.path.join(os.environ.get("TMPDIR", "/tmp"), HOOK_NAME, f"{safe}.json")


def first_time(session, key):
    path = seen_path(session)
    try:
        with open(path, encoding="utf-8") as fh:
            seen = set(json.load(fh))
    except (OSError, ValueError, TypeError):
        seen = set()
    if key in seen:
        return False
    seen.add(key)
    try:
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "w", encoding="utf-8") as fh:
            json.dump(sorted(seen), fh)
    except OSError:
        pass
    return True


def main(argv=None):
    try:
        payload = json.load(sys.stdin)
    except Exception:
        return 0
    if not isinstance(payload, dict):
        return 0
    ti = payload.get("tool_input") or {}
    path = ti.get("file_path") or ti.get("notebook_path") or ""
    if not is_instruction_file(path):
        return 0
    found = findings(added_text(payload))
    session = str(payload.get("session_id") or "")
    fresh = [
        (kind, what) for kind, what in found if first_time(session, f"{path}:{kind}")
    ]
    if not fresh:
        return 0
    name = os.path.basename(path)
    text = (
        f"instructions-audit: this edit of {name} adds "
        + "; ".join(what for _, what in fresh)
        + ". The file is loaded into future sessions as instructions, so check it is what you meant "
        "(a documentation file may quote such a line; then ignore this). Warning only — nothing was blocked."
    )
    print(
        json.dumps(
            {
                "hookSpecificOutput": {
                    "hookEventName": "PostToolUse",
                    "additionalContext": text,
                }
            },
            ensure_ascii=False,
        )
    )
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except SystemExit:
        raise
    except BaseException:
        sys.exit(0)
