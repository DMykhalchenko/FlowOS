#!/usr/bin/env python3
"""PreToolUse guard — block command substitution inside DOUBLE quotes in the CLI commands that
carry long prose in a double-quoted argument.

A `flowos msg send "… ` … ` …"`, `flowos issue create "… ` … `"`, or a `gh issue/pr create
--body "… $(…) …"` has its content substituted by BASH before the CLI is ever executed. The text
silently loses content, or splices in unrelated command output. This is not fixable anywhere
downstream: by the time the CLI sees its argv, substitution has already happened and the original
text no longer exists — the CLI cannot tell it from text a human genuinely typed. The PreToolUse
layer is the ONLY place this is catchable, because it sees the command line *before* bash expands it
(flowos-ops#799). A mangled chat message is read once by a human who can ask again; a mangled issue
body becomes the durable record everyone works from afterwards (flowos-ops#834).

Precise by design (Tesseract's constraint — a guard that over-blocks gets switched off, and a
disabled guard is worse than none):
  • Do NOT block the backtick character. Inside SINGLE quotes a backtick is completely safe —
    bash never touches it, and it appears legitimately in markdown, scripts and heredocs. A naive
    character search would reject a valid `flowos msg send '… `code` …'`.
  • The dangerous construct is precisely a backtick or `$(` inside DOUBLE quotes, the only context
    where substitution occurs. So this is a LEXICAL, quote-state check — like flowos-first-guard's
    shlex approach — not a character scan.
  • A backslash-escaped backtick/`$` inside double quotes (`\\`…\\``) is literal and passes.
  • `--file` / `--stdin` / `--body-file` / heredoc forms carry no such double-quoted text and pass.

Only a fixed set of prose-carrying commands is inspected; every other command passes untouched. The
whole-command quote-state walk is command-agnostic, so it covers every prose flag of a recognised
command (`flowos issue create`'s --objective/--actual/--dod/--criteria/--diagrams-reviewed and its
title, `gh`'s --body/--title) without enumerating them — a new prose flag is covered automatically.

Fail-open, like the sibling guards: any parse problem, or an unrecognised command, exits 0. Override
with a real leading `FLOWOS_GUARD_OFF=1` env assignment, or a `flowos-guard:allow` marker in the
command.

Known limitation (under-blocks, never false-blocks): a guarded command that is not the first command
in a chain (`echo x && flowos msg send "…$(y)…"`) is not inspected. And `$VAR` / `${VAR}` variable
expansion is out of scope: the issue targets command substitution (backtick / `$(`), and a bare `$`
in prose is common enough that blocking it would cost more trust than it saves.

A second, related hazard (flowos-ops#861): an ASCII apostrophe INSIDE a single-quoted argument is not
a quote character in the author's intent — it is a letter in Ukrainian, Russian, English (`don't`),
French — but bash treats it as the closing quote regardless of intent. Everything after it is
re-parsed as shell code: worse than the double-quote case above, because the tail is *executed*, not
merely expanded. Prose flags are exactly where apostrophes occur, so this is checked for the same
guarded commands, with its own quote-state walk (`has_unsafe_single_quote_concat`): a single-quoted
region that closes and is immediately followed by more non-whitespace, non-quote text is flagged. The
deliberate escape idiom `'a'"'"'b'` (quote, then an adjacent quote character) is not flagged. Because
this exact bug can itself make the whole command unbalance-quote (an odd number of `'` once the stray
apostrophe is counted), command identification falls back to the words before the first quote
character when `shlex.split` fails — the failure this guard exists to catch must not also blind it.
"""

import json
import os
import re
import sys

_ENV_ASSIGN = re.compile(r"^[A-Za-z_][A-Za-z0-9_]*=")
_WRAPPERS = {
    "sudo",
    "env",
    "command",
    "nohup",
    "time",
    "builtin",
    "exec",
    "setsid",
    "stdbuf",
}
_OPERATORS = ";&|\n"

# Per-command file-based remedy line(s) shown in the block message. `flowos issue create` has NO
# file-input flag (verified against its --help), so its only remedies are single-quoting or
# backslash-escaping — do not invent a --file for it.
_FILE_REMEDY = {
    "flowos msg send": [
        "  • from a file:    flowos msg send --file message.md",
        "  • from stdin:     flowos msg send --stdin <<'EOF' … EOF",
    ],
    "gh issue create": ["  • from a file:    gh issue create --body-file body.md"],
    "gh pr create": ["  • from a file:    gh pr create --body-file body.md"],
    "flowos issue create": [],  # no file-input flag; single-quote / escape are the remedies
    "handoff.py write": [
        "  • from a file:    python3 .claude/hooks/handoff.py write --next-file next.md [--note-file notes.md]",
        "  • from stdin:     python3 .claude/hooks/handoff.py write --next-file - <<'EOF' … EOF",
    ],
}


def _block_message(label):
    """A command-aware block message: the universal single-quote / escape remedies always apply;
    the file-based remedy is appended only for commands that actually offer one."""
    lines = [
        f"🚫 `{label}` with a backtick or $(...) INSIDE DOUBLE QUOTES.",
        "Bash runs the substitution BEFORE the CLI sees the text, so the argument silently loses",
        "content or splices in command output — and it cannot be recovered downstream",
        "(flowos-ops#799, flowos-ops#834).",
        "",
        "Keep the text intact — pick one:",
        "  • single quotes:  '… `code` …'          (bash never touches backticks in '')",
        '  • escape it:      "… \\`code\\` and \\$(x) …"   (backslash makes them literal)',
    ]
    lines.extend(_FILE_REMEDY.get(label, []))
    lines.append("")
    lines.append(
        f"Genuinely need the shell value substituted? FLOWOS_GUARD_OFF=1 {label} …"
    )
    return "\n".join(lines)


def _apostrophe_block_message(label):
    """A command-aware block message for the apostrophe-inside-single-quotes case (flowos-ops#861)."""
    lines = [
        f"🚫 `{label}` has an apostrophe INSIDE A SINGLE-QUOTED ARGUMENT.",
        "Bash treats that apostrophe as the closing quote, whatever you meant it as — the text",
        "loses its ending, and the remainder is re-parsed as shell code and can EXECUTE",
        "(flowos-ops#799, flowos-ops#834, flowos-ops#861).",
        "",
        "Keep the text intact — pick one:",
        "  • escape the apostrophe:  'it'\"'\"'s fine'   (close, quote one ', reopen)",
    ]
    lines.extend(_FILE_REMEDY.get(label, []))
    lines.append("")
    lines.append(
        f"Genuinely need the literal apostrophe unescaped? FLOWOS_GUARD_OFF=1 {label} …"
    )
    return "\n".join(lines)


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


def guarded_command(tokens):
    """Return a short label for the prose-carrying command this is, or None. Recognises the
    commands whose double-quoted argument bash would silently mangle: `flowos msg send` (and the
    `flowos msg "…"` shorthand), `flowos issue create`, and `gh issue/pr create`."""
    rest = _strip_leading(tokens)
    if len(rest) < 2:
        return None
    if rest[0] == "flowos":
        if rest[1] == "msg":
            return "flowos msg send"
        if rest[1] == "issue" and len(rest) >= 3 and rest[2] == "create":
            return "flowos issue create"
    if (
        rest[0] == "gh"
        and len(rest) >= 3
        and rest[1] in ("issue", "pr")
        and rest[2] == "create"
    ):
        return f"gh {rest[1]} create"
    # flowos-ops#2927: the hand-off that must survive a /clear carries free prose in --next / --note.
    if (
        os.path.basename(rest[0]).startswith("python")
        and len(rest) >= 3
        and os.path.basename(rest[1]) == "handoff.py"
        and rest[2] == "write"
    ):
        return "handoff.py write"
    return None


def leading_words(command):
    """Word-split the command up to its first quote character. Used only when `shlex.split` fails
    on the whole command — which the apostrophe-in-single-quotes bug itself causes (a stray `'`
    inside prose makes the total quote count odd) — so command identification survives the exact
    failure this guard exists to catch."""
    prefix = re.match(r"^[^'\"]*", command).group(0)
    return prefix.split()


def has_unsafe_single_quote_concat(command):
    """Walk the raw command tracking quote state; return True when a single-quoted region closes
    and is immediately followed by more non-whitespace text that is not a legitimate continuation
    (whitespace, end of string, an operator, or another quote character starting a new segment —
    the `'a'"'"'b'` escape idiom). That shape means the closing `'` was not a delimiter the author
    intended — an apostrophe in prose — and bash re-parses everything after it as shell code."""
    i, n = 0, len(command)
    in_single = in_double = False
    while i < n:
        c = command[i]
        if in_double:
            if c == "\\" and i + 1 < n and command[i + 1] in '`$"\\':
                i += 2
                continue
            if c == '"':
                in_double = False
            i += 1
            continue
        if in_single:
            if c == "'":
                in_single = False
                nxt = command[i + 1] if i + 1 < n else ""
                if nxt and nxt not in " \t\n'\"" and nxt not in _OPERATORS:
                    return True
            i += 1
            continue
        # unquoted
        if c == "'":
            in_single = True
        elif c == '"':
            in_double = True
        elif c in _OPERATORS:
            break
        i += 1
    return False


def has_substitution_in_double_quotes(command):
    """Walk the raw command tracking quote state; return True on an unescaped backtick or `$(` that
    falls inside a double-quoted region. Stops at the first UNQUOTED shell operator, so only the
    guarded command itself is inspected, never a chained neighbour."""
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
            if c == "\\" and i + 1 < n and command[i + 1] in '`$"\\':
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
    if (
        command.lstrip().startswith("FLOWOS_GUARD_OFF=1")
        or "flowos-guard:allow" in command
    ):
        return 0

    import shlex

    try:
        tokens = shlex.split(command)
    except ValueError:
        # Unbalanced quotes — often caused by the apostrophe bug this guard checks for below, so
        # fall back to the words before the first quote instead of blanket fail-open.
        tokens = leading_words(command)

    label = guarded_command(tokens)
    if label is None:
        return 0

    if has_substitution_in_double_quotes(command):
        sys.stderr.write(_block_message(label).strip() + "\n")
        return 2

    if has_unsafe_single_quote_concat(command):
        sys.stderr.write(_apostrophe_block_message(label).strip() + "\n")
        return 2

    return 0


if __name__ == "__main__":
    sys.exit(main())
