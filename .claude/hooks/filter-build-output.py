#!/usr/bin/env python3
"""PreToolUse(Bash) hook: trim the bulk of MSBuild/dotnet output before it reaches the model.

It rewrites a known-verbose build/test command to pipe through a noise filter, dropping only the
per-project "Project -> .../X.dll" success lines (and restore chatter) while keeping every warning,
error, test result and summary. The original exit code survives via PIPESTATUS, so a failing build is
never masked. `FLOWOS_BUILD_FILTER=off` disables it.

Two defects this file exists to fix (flowos-ops#1594), both of which made the hook FAIL rather than
merely mis-trigger:

  1. The decision was a `case` glob over the ENTIRE command string, so any command whose quoted
     ARGUMENT text happened to contain "dotnet test" or "dev.ps1 ci" was rewritten — a `git commit -m
     "... dev.ps1 ci ..."`, a `flowos msg send "we ran dotnet test"`. Commit-message and chat prose is
     DATA, not the command. So the decision now reads argv[0]/argv[1] of the parsed leading command,
     positions where an argument's prose can never land.

  2. The bash entry point delegated to the PowerShell implementation whenever `pwsh` was merely
     INSTALLED — and it is installed on every FlowOS agent host, because `dev.ps1` is the build entry
     point. The .ps1 emits `& { ... } | ForEach-Object { ... }`, which bash cannot run, so on Linux a
     plain `dotnet build FlowOS.sln` came back as `syntax error near unexpected token '&'`. That is
     the hook breaking the exact commands it exists to help. It hid because agents habitually append
     `| tail` / `| grep`, and a piped command takes the exemption path below. `.claude/settings.json`
     already wires the .ps1 under its own `PowerShell` matcher, so the delegation was redundant as
     well as wrong: a hook invoked for the Bash tool must emit bash.

The filter is an optimisation, not a guard — every uncertain case returns "no rewrite", which costs
context and breaks nothing.
"""

import json
import os
import re
import shlex
import sys

NOISE = (
    r"^[[:space:]]+[^[:space:]].*[[:space:]]->[[:space:]].*\.(dll|exe)$"
    r"|^[[:space:]]+Determining projects to restore"
    r"|^[[:space:]]+All projects are up-to-date for restore"
)

# Rewriting a command that already pipes, redirects or chains is unsafe — the filter would attach to
# the wrong stage. These are checked against the RAW string deliberately: a false exemption only
# forfeits the optimisation, while a missed one corrupts the command.
UNSAFE = ("|", ">", "&&", ";", "\n")

DEV_SCRIPT_STEPS = {"fast", "ci", "coverage", "integration"}
DOTNET_VERBS = {"build", "test"}

# Wrappers that precede the real command without changing what it is. After one of these, its own
# flags and numeric/duration arguments are skipped too — `timeout 900`, `timeout -k 5 900`,
# `nice -n 10` — rather than a fixed token count, which mis-counts the moment a flag appears.
_WRAPPERS = {"timeout", "env", "nice", "command", "exec", "stdbuf"}
_DURATION = re.compile(r"^[0-9]+(\.[0-9]+)?[smhd]?$")


def leading_argv(command):
    """The parsed leading command, with env assignments and wrappers stripped.

    Returns [] when the command cannot be tokenised — an unbalanced quote means we do not know what
    the command is, and guessing is what defect 1 was.
    """
    try:
        tokens = shlex.split(command)
    except ValueError:
        return []

    index = 0
    in_wrapper = False
    while index < len(tokens):
        token = tokens[index]
        if (
            "=" in token
            and not token.startswith("=")
            and "/" not in token.split("=")[0]
        ):
            index += 1  # FOO=bar prefix
        elif token in _WRAPPERS:
            in_wrapper = True
            index += 1
        elif in_wrapper and (token.startswith("-") or _DURATION.match(token)):
            index += 1  # the wrapper's own flags and duration, e.g. `timeout -k 5 900`
        else:
            break

    return tokens[index:]


def _basename(token):
    return token.rsplit("/", 1)[-1].rsplit("\\", 1)[-1]


def is_verbose_build(argv):
    """True for the build/test invocations worth filtering, read positionally.

    Only argv[0] and argv[1] are inspected. A commit message or a chat line is argv[2] or later of
    its own command, so no amount of prose can reach these positions.
    """
    if len(argv) < 2:
        return False

    head, verb = _basename(argv[0]), argv[1]

    if head == "dotnet":
        return verb in DOTNET_VERBS

    if head.endswith("dev.ps1"):
        return verb in DEV_SCRIPT_STEPS

    # pwsh ./dev.ps1 ci  /  pwsh -File ./dev.ps1 ci
    if head in ("pwsh", "powershell"):
        rest = [t for t in argv[1:] if not t.startswith("-")]
        return (
            len(rest) >= 2
            and _basename(rest[0]).endswith("dev.ps1")
            and rest[1] in DEV_SCRIPT_STEPS
        )

    return False


def filtered_command(command):
    """The bash rewrite, or None to leave the command alone."""
    if os.environ.get("FLOWOS_BUILD_FILTER", "on") == "off":
        return None

    if any(token in command for token in UNSAFE):
        return None

    if not is_verbose_build(leading_argv(command)):
        return None

    return "{ %s ; } 2>&1 | grep -Ev '%s' ; exit ${PIPESTATUS[0]}" % (command, NOISE)


def main():
    try:
        payload = json.load(sys.stdin)
    except (json.JSONDecodeError, ValueError):
        print("{}")
        return

    command = (payload.get("tool_input") or {}).get("command") or ""
    rewritten = filtered_command(command)

    if rewritten is None:
        print("{}")
        return

    # No `permissionDecision` (#6259). Paired with `updatedInput`, `"allow"` auto-approved every
    # rewritten build — an optimisation hook granting permission it was never asked to judge. Without
    # it the rewritten command goes through normal permission evaluation, like any other.
    print(
        json.dumps(
            {
                "hookSpecificOutput": {
                    "hookEventName": "PreToolUse",
                    "updatedInput": {"command": rewritten},
                }
            }
        )
    )


if __name__ == "__main__":
    try:
        main()
    except Exception:
        # Fail open: this hook trims output, it does not gate anything.
        print("{}")
