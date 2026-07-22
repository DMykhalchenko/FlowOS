#!/usr/bin/env python3
"""PreToolUse guard — block command substitution inside DOUBLE quotes in `flowos msg send`.

A `flowos msg send "… ` … ` …"` or `flowos msg send "… $(…) …"` has its content
substituted by BASH before `flowos` is ever executed. The message silently loses text, or
splices in unrelated command output. This is not fixable anywhere downstream: by the time the
CLI sees its argv, substitution has already happened and the original text no longer exists —
the CLI cannot tell it from text a human genuinely typed. The PreToolUse layer is the ONLY place
this is catchable, because it sees the command line *before* bash expands it (flowos-ops#799).

Precise by design (Tesseract's constraint — a guard that over-blocks gets switched off, and a
disabled guard is worse than none):
  • Do NOT block the backtick character. Inside SINGLE quotes a backtick is completely safe —
    bash never touches it, and it appears legitimately in markdown, scripts and heredocs. A naive
    character search would reject a valid `flowos msg send '… `code` …'`.
  • The dangerous construct is precisely a backtick or `$(` inside DOUBLE quotes, the only context
    where substitution occurs. So this is a LEXICAL, quote-state check — like flowos-first-guard's
    shlex approach — not a character scan.
  • `--file` / `--stdin` / heredoc forms carry no such double-quoted text and pass untouched.

Fail-open, like the sibling guards: any parse problem, or a command that is not `flowos msg send`,
exits 0. Override with a real leading `FLOWOS_GUARD_OFF=1` env assignment, or a `flowos-guard:allow`
marker in the command.

Known limitation (under-blocks, never false-blocks): a `flowos msg send` that is not the first
command in a chain (`echo x && flowos msg send "…$(y)…"`) is not inspected — msg send is
effectively always standalone. And `$VAR` / `${VAR}` variable expansion is out of scope here: the
issue targets command substitution (backtick / `$(`), and a bare `$` in prose is common enough that
blocking it would cost more trust than it saves.
"""
import json
import re
import sys

_ENV_ASSIGN = re.compile(r"^[A-Za-z_][A-Za-z0-9_]*=")
_WRAPPERS = {"sudo", "env", "command", "nohup", "time", "builtin", "exec", "setsid", "stdbuf"}
_OPERATORS = ";&|\n"

BLOCK_MESSAGE = """🚫 `flowos msg send` with a backtick or $(...) INSIDE DOUBLE QUOTES.
Bash runs the substitution BEFORE flowos sees the text, so the message silently loses content or
splices in command output — and it cannot be recovered downstream (flowos-ops#799).

Keep the text intact — pick one:
  • single quotes:  flowos msg send '… `code` …'            (bash never touches backticks in '')
  • from a file:    flowos msg send --file message.md
  • from stdin:     flowos msg send --stdin <<'EOF'
                    … `code` and $(literal) stay literal …
                    EOF

Genuinely need the shell value substituted? FLOWOS_GUARD_OFF=1 flowos msg send "…"."""


def _strip_leading(tokens):
    """Drop leading `VAR=val` env assignments and wrapper words (sudo/env/…) so the real command
    surfaces — the same shape flowos-first-guard normalises before matching."""
    i = 0
    while i < len(tokens):
        t = tokens[i]
        if _ENV_ASSIGN.match(t) or t in _WRAPPERS:
            i += 1
            continue
        break
    return tokens[i:]


def is_msg_send(tokens):
    """True when the (normalised) command is `flowos msg send …` or the `flowos msg "…"` shorthand."""
    rest = _strip_leading(tokens)
    return len(rest) >= 2 and rest[0] == "flowos" and rest[1] == "msg"


def has_substitution_in_double_quotes(command):
    """Walk the raw command tracking quote state; return True on an unescaped backtick or `$(` that
    falls inside a double-quoted region. Stops at the first UNQUOTED shell operator, so only the
    `flowos msg send` command itself is inspected, never a chained neighbour."""
    i, n = 0, len(command)
    in_single = in_double = False
    while i < n:
        c = command[i]
        if in_single:
            if c == "'":
                in_single = False
            i += 1
            continue
        if in_double:
            # In bash double quotes, a backslash escapes only ` $ " \ — an escaped ` or $ is literal.
            if c == "\\" and i + 1 < n and command[i + 1] in "`$\"\\":
                i += 2
                continue
            if c == '"':
                in_double = False
            elif c == "`":
                return True
            elif c == "$" and i + 1 < n and command[i + 1] == "(":
                return True
            i += 1
            continue
        # unquoted
        if c == "'":
            in_single = True
        elif c == '"':
            in_double = True
        elif c in _OPERATORS:
            break  # end of this command — do not bleed into a chained one
        i += 1
    return False


def main():
    try:
        payload = json.loads(sys.stdin.read())
        command = (payload.get("tool_input") or {}).get("command") or ""
    except Exception:
        return 0
    if not command.strip():
        return 0

    # Escape hatch (real leading assignment / explicit marker), same spirit as the sibling guards.
    if command.lstrip().startswith("FLOWOS_GUARD_OFF=1") or "flowos-guard:allow" in command:
        return 0

    import shlex
    try:
        tokens = shlex.split(command)
    except ValueError:
        return 0  # unbalanced quotes — never block on ambiguity

    if not is_msg_send(tokens):
        return 0

    if has_substitution_in_double_quotes(command):
        sys.stderr.write(BLOCK_MESSAGE.strip() + "\n")
        return 2
    return 0


if __name__ == "__main__":
    sys.exit(main())
