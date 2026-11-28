#!/usr/bin/env python3
"""grant-check — an ssh to a FlowOS host needs a live grant for THIS session (flowos-ops#2993/#2916, layer 7).

`PreToolUse(Bash)`. The owner's table of scopes names `ssh:staging` (60 min) and `ssh:prod` (15 min, the
#2916 case). Layers 1–3 made the grant: the owner's one-shot phrase, redeemed by `grant-redeem` into the
daemon's store for one session. This hook is the first thing that ASKS for one outside the secrets verbs:
before a Bash command runs, it works out which host aliases an `ssh`/`scp`/`sftp`/`rsync` in the command
would reach, and asks the daemon `flowos grant check <scope> --session <id>` for each.

What it decides, each a test:

* **Not granted → refused (exit 2)**, naming the scope and how to get it: `flowos grant request <scope> <minutes>
  --reason "<why>"` — the owner gets a card with Approve / Deny and his click grants it (flowos-ops#3045). The old
  way stays as the stated fallback: the line the owner mints (`flowos grant mint ssh:prod 15 --session <id>`) and
  pastes into this chat.
* **Granted → silent.** **No FlowOS host in the command → silent**, and no process is started.
* **`ssh -G`, `-V` and a bare `ssh` connect to nothing** — `ssh -G flowos-prod` is how AGENTS.md → *Production*
  tells whether prod is reachable at all, so it passes.
* **Could not ask → allowed, and says so** (`additionalContext`): no `flowos` on PATH, a CLI without `grant`
  (this host's CLI is older than flowos-ops#2997), a daemon that is down or slower than
  `FLOWOS_GRANT_CHECK_TIMEOUT`. A daemon outage is exactly when someone needs to look at the host, and the
  rules of AGENTS.md → *Production* stay in force without this hook. Only the daemon's own answer «is not
  granted» refuses; any other failure is «not verified», never «granted» and never «refused».
* **`flowos stand drift|health|version|apply|recreate --stand prod` needs `ssh:prod` too** (flowos-ops#3194, the owner's ruling 2026-11-28):
  the CLI opens the ssh itself, so a hook that read only `ssh` words let an agent read prod with no grant. A help page and `--stand staging`
  are not covered.
* **No override switch.** Every other guard here has a `FLOWOS_*_OFF=1`; this one does not, because the
  command line is written by the agent the gate is for. The way through is a grant.

The limits, stated because a guard that hides them reads as a wall:

* **It reads the command, not the connection.** A host reached by a name built at run time (`ssh "$H"`,
  `H=flowos-prod; ssh $H`), through a script (`./deploy.sh`), a wrapper this file does not unwrap, or by
  the host's raw address is not seen. Aliases are matched by name (`flowos`, `flowos-prod*`, and the hosts
  `FLOWOS_STAGING_HOST` / `FLOWOS_PROD_HOST` name when set); the addresses themselves are never written in
  a tracked file (AGENTS.md → *Internal identifiers*).
* **One scope covers the whole session, not the command.** The grant says «this session may ssh to prod for
  15 minutes»; it cannot tell a log read from a restart. AGENTS.md → *Forbidden Without Explicit Approval*
  (restart, write, promote on prod) is not widened by it.
* **A command that cannot be parsed** (unbalanced quotes) names no host to this hook and passes with a note.
* This is a floor under the permission lists and `core-guard`, not a replacement for them.

The log (`$TMPDIR/flowos-grant-check/log.jsonl`) holds the scope, the outcome and 8 characters of the session,
never the command line. Settings wiring is protected core and the owner's; this file does nothing until
`settings.json` calls it.
"""

import json
import os
import re
import shlex
import shutil
import subprocess
import sys
import time

TIMEOUT = float(os.environ.get("FLOWOS_GRANT_CHECK_TIMEOUT", "10"))
MAX_DEPTH = 3

REMOTE_PROGRAMS = {"ssh", "scp", "sftp", "rsync"}
WRAPPERS = {
    "sudo",
    "env",
    "nice",
    "nohup",
    "exec",
    "command",
    "time",
    "setsid",
    "stdbuf",
    "timeout",
    "xargs",
    "watch",
}
# short options of those wrappers that take their value as the next word (`xargs -n 1 ssh …`, `watch -n 1 ssh …`)
WRAPPER_VALUE_OPTIONS = {"xargs": set("IiLnPdEsa"), "watch": set("ndw")}
# find runs the words after these as a command
FIND_EXEC = {"-exec", "-execdir", "-ok", "-okdir"}
SHELLS = {"bash", "sh", "zsh", "dash"}
# words that open a command in a compound statement: `if c; then ssh …; fi`, `for …; do ssh …; done`, `{ ssh …; }`
RESERVED = {
    "if",
    "then",
    "else",
    "elif",
    "fi",
    "do",
    "done",
    "while",
    "until",
    "!",
    "{",
    "}",
}
# ssh options that take a value as the next word (or attached: -p22)
SSH_VALUE_OPTIONS = set("bcDEeFIiJLlmOopQRSWw")
# the same for scp / sftp / rsync, where the operands are paths and only an option's value must be skipped
COPY_VALUE_OPTIONS = {
    "scp": set("cFiJloPS"),
    "sftp": set("BbcDFiJlOoPRSs"),
    "rsync": set(),
}

SCOPE_PROD = "ssh:prod"
SCOPE_STAGING = "ssh:staging"
# flowos-ops#3194: `flowos stand <verb> --stand prod` reaches the prod host over ssh INSIDE the CLI, where the command line shows no ssh. These are the verbs of
# `flowos stand` that read or change a stand through that ssh (`seed` has no prod target).
STAND_VERBS = {"drift", "health", "version", "apply", "recreate"}
HELP_FLAGS = {"--help", "-h", "-?"}
HEREDOC = re.compile(r"<<-?\s*(['\"]?)(\w+)\1")
ASSIGNMENT = re.compile(r"^[A-Za-z_][A-Za-z0-9_]*=")
HOST_PART = re.compile(r"^(?:[^@/:\s]+@)?(\[[^\]]+\]|[^@/:\s]+):")


def state_dir():
    base = os.environ.get("TMPDIR") or "/tmp"
    return os.path.join(base, "flowos-grant-check")


def log(scope, outcome, session):
    """One row per decision: when, which scope, which session (first 8 characters), what came of it."""
    try:
        os.makedirs(state_dir(), exist_ok=True)
        with open(os.path.join(state_dir(), "log.jsonl"), "a", encoding="utf-8") as fh:
            row = {
                "at": time.time(),
                "scope": scope,
                "session": session[:8],
                "outcome": outcome,
            }
            fh.write(json.dumps(row) + "\n")
    except OSError:
        pass


def strip_heredocs(command):
    """Drops the BODY of every heredoc, which is text and not a command."""
    kept, delimiter = [], None
    for line in command.splitlines():
        if delimiter is not None:
            if line.strip() == delimiter:
                delimiter = None
            continue
        kept.append(line)
        found = HEREDOC.search(line)
        if found:
            delimiter = found.group(2)
    return "\n".join(kept)


def find_close(text, start):
    """Index just past the `)` that closes the `$(` whose body starts at `start` (end of text when unclosed)."""
    depth, single, double, i = 1, False, False, start
    while i < len(text):
        char = text[i]
        if char == "\\" and not single:
            i += 2
            continue
        if char == "'" and not double:
            single = not single
        elif char == '"' and not single:
            double = not double
        elif not single and not double:
            if char == "(":
                depth += 1
            elif char == ")":
                depth -= 1
                if depth == 0:
                    return i + 1
        i += 1
    return len(text)


def extract_substitutions(text):
    """(text with every command substitution replaced by a word, the bodies of those substitutions).

    `$(…)` and backticks run a command, in double quotes too; inside SINGLE quotes they are text, so a markdown
    message that quotes `ssh flowos-prod` does not count as running it.
    """
    out, bodies, single, double, i = [], [], False, False, 0
    while i < len(text):
        char = text[i]
        if char == "\\" and not single:
            out.append(text[i : i + 2])
            i += 2
            continue
        if char == "'" and not double:
            single = not single
        elif char == '"' and not single:
            double = not double
        elif not single and text.startswith("$(", i):
            end = find_close(text, i + 2)
            bodies.append(text[i + 2 : end - 1 if text[end - 1 : end] == ")" else end])
            out.append("SUBST")
            i = end
            continue
        elif not single and char == "`":
            end = i + 1
            while end < len(text) and text[end] != "`":
                end += 2 if text[end] == "\\" else 1
            bodies.append(text[i + 1 : end])
            out.append("SUBST")
            i = end + 1
            continue
        out.append(char)
        i += 1
    return "".join(out), bodies


def analyse(command, depth=0):
    """The scopes a command line would reach, command substitutions and `bash -c` bodies included."""
    text, bodies = extract_substitutions(strip_heredocs(command))
    needed = scopes_for(split_commands(text), depth)
    if depth < MAX_DEPTH:
        for body in bodies:
            for scope in analyse(body, depth + 1):
                if scope not in needed:
                    needed.append(scope)
    return needed


def split_commands(text):
    """Token lists, one per simple command. Raises ValueError when the text cannot be read."""
    text = text.replace("\\\n", " ").replace("\n", " ; ")
    lexer = shlex.shlex(text, posix=True, punctuation_chars=True)
    lexer.whitespace_split = True
    lexer.commenters = ""
    commands, current = [], []
    for token in lexer:
        if token and set(token) <= set(";&|()\n"):
            if current:
                commands.append(current)
            current = []
        else:
            current.append(token)
    if current:
        commands.append(current)
    return commands


def program_index(tokens):
    """Index of the program word, past leading assignments and wrappers (`env X=1`, `timeout 30`, `sudo -n`)."""
    i = 0
    while i < len(tokens):
        word = os.path.basename(tokens[i])
        if ASSIGNMENT.match(tokens[i]) or tokens[i] in RESERVED:
            i += 1
        elif word in WRAPPERS:
            i += 1
            while i < len(tokens):
                option = tokens[i]
                if option.startswith("-") and (
                    len(option) == 2
                    and option[1] in WRAPPER_VALUE_OPTIONS.get(word, "")
                ):
                    i += 2
                elif (
                    option.startswith("-")
                    or ASSIGNMENT.match(option)
                    or (word == "timeout" and re.fullmatch(r"[\d.]+[smhd]?", option))
                ):
                    i += 1
                else:
                    break
        else:
            return i
    return None


def classify_host(name):
    """The scope a host name needs, or None for a host that is not one of ours."""
    host = name.strip().strip("[]").lower()
    if not host or "$" in host or "`" in host:
        return None
    prod_host = (os.environ.get("FLOWOS_PROD_HOST") or "").strip().lower()
    staging_host = (os.environ.get("FLOWOS_STAGING_HOST") or "").strip().lower()
    if host.startswith("flowos-prod") or (prod_host and host == prod_host):
        return SCOPE_PROD
    if (
        host == "flowos"
        or host.startswith("flowos-")
        or (staging_host and host == staging_host)
    ):
        return SCOPE_STAGING
    return None


def ssh_targets(args):
    """(hosts, connects). `connects` is False for -G / -V, which only print and never open a connection."""
    hosts, destination_seen, connects = [], False, True
    i = 0
    while i < len(args):
        word = args[i]
        i += 1
        if word == "--":
            continue
        if word.startswith("-") and len(word) > 1:
            for pos, char in enumerate(word[1:], start=1):
                if char in "GV":
                    connects = False
                if char in SSH_VALUE_OPTIONS:
                    value = (
                        word[pos + 1 :]
                        if pos + 1 < len(word)
                        else (args[i] if i < len(args) else "")
                    )
                    if pos + 1 >= len(word):
                        i += 1
                    if char == "J":
                        hosts.extend(
                            part.split("@")[-1].split(":")[0]
                            for part in value.split(",")
                        )
                    elif char == "o" and value.lower().startswith("proxyjump"):
                        hosts.extend(
                            part.split("@")[-1].split(":")[0]
                            for part in value.split("=", 1)[-1].split(",")
                        )
                    break
            continue
        if not destination_seen:
            destination_seen = True
            hosts.append(
                re.sub(r"^ssh://", "", word).split("@")[-1].split(":")[0].split("/")[0]
            )
    return hosts, connects and destination_seen


def copy_targets(program, args):
    """Hosts named as `[user@]host:path` operands of scp / sftp / rsync (and an sftp destination)."""
    value_options = COPY_VALUE_OPTIONS[program]
    hosts, i = [], 0
    while i < len(args):
        word = args[i]
        i += 1
        if word.startswith("-") and len(word) > 1:
            if len(word) == 2 and word[1] in value_options:
                i += 1
            continue
        found = HOST_PART.match(word)
        if found:
            hosts.append(found.group(1))
        elif program == "sftp":
            hosts.append(word.split("@")[-1])
    return hosts


def stand_scope(args):
    """`ssh:prod` for `flowos stand <verb> --stand prod` (flowos-ops#3194), else None. A help page connects to nothing; staging is not covered (the
    owner's ruling was about prod, and `stand version --stand staging` is the release preflight's own read)."""
    words = [w for w in args if not w.startswith("-")]
    if len(words) < 2 or words[0] != "stand" or words[1] not in STAND_VERBS:
        return None
    if any(w in HELP_FLAGS for w in args):
        return None
    for at, word in enumerate(args):
        if word == "--stand" and at + 1 < len(args) and args[at + 1].lower() == "prod":
            return SCOPE_PROD
        if word.lower() == "--stand=prod":
            return SCOPE_PROD
    return None


def scopes_for(tokens_list, depth=0):
    """The scopes this command would reach, in a stable order."""
    needed = []
    for tokens in tokens_list:
        index = program_index(tokens)
        if index is None:
            continue
        program, args = os.path.basename(tokens[index]), tokens[index + 1 :]
        hosts = []
        if program == "ssh":
            hosts, connects = ssh_targets(args)
            if not connects:
                hosts = []
        elif program in COPY_VALUE_OPTIONS:
            hosts = copy_targets(program, args)
        elif program == "flowos":
            scope = stand_scope(args)
            if scope and scope not in needed:
                needed.append(scope)
        elif program == "find":
            for at, word in enumerate(args):
                if word in FIND_EXEC:
                    for scope in scopes_for([args[at + 1 :]], depth):
                        if scope not in needed:
                            needed.append(scope)
        elif depth < MAX_DEPTH and (
            program == "eval" or (program in SHELLS and "-c" in args)
        ):
            at = 0 if program == "eval" else args.index("-c") + 1
            inner = " ".join(args[at:]) if program == "eval" else args[at : at + 1]
            for text in [inner] if isinstance(inner, str) else inner:
                try:
                    for scope in analyse(text, depth + 1):
                        if scope not in needed:
                            needed.append(scope)
                except ValueError:
                    pass
        for host in hosts:
            scope = classify_host(host)
            if scope and scope not in needed:
                needed.append(scope)
    return needed


def ask(scope, session):
    """'granted', 'denied' or ('unknown', why). Only the daemon's own «is not granted» is a denial."""
    exe = shutil.which("flowos")
    if exe is None:
        return "unknown", "the flowos CLI is not on PATH"
    try:
        done = subprocess.run(
            [exe, "grant", "check", scope, "--session", session],
            capture_output=True,
            text=True,
            timeout=TIMEOUT,
            env={**os.environ, "NO_COLOR": "1"},
        )
    except subprocess.TimeoutExpired:
        return "unknown", f"flowos did not answer within {TIMEOUT:g}s"
    except OSError as err:
        return "unknown", f"flowos could not run ({err.__class__.__name__})"
    output = " ".join(((done.stdout or "") + " " + (done.stderr or "")).split())
    if done.returncode == 0:
        return "granted", ""
    # flowos-ops#3014: a CLI that carries it exits 2 when it could not get an answer (no session, daemon
    # unreachable) and 1 only when the daemon said «not granted» — the code decides, whatever the message says.
    if done.returncode == 2:
        return "unknown", output[:200] or "flowos could not get an answer (exit 2)"
    # Exit 1 is still read together with the wording: a CLI older than that change exits 1 for both answers,
    # and a hook cannot tell which CLI it is talking to. Drop this clause when no host runs such a CLI.
    if done.returncode == 1 and "is not granted" in output:
        return "denied", ""
    return "unknown", output[:200] or f"flowos exited {done.returncode}"


def refusal(denied, session):
    lines = [
        f"grant-check: {', '.join(denied)} needs a live grant for this session, and there is none."
    ]
    # flowos-ops#3045: the owner grants with a button on a card the daemon posts, not with a phrase carried through the chat.
    for scope in denied:
        minutes = 15 if scope == SCOPE_PROD else 60
        lines.append(
            f'  To get it:  flowos grant request {scope} {minutes} --reason "<why>"'
            "  — the owner gets a card with Approve / Deny; once he presses Approve, repeat this call."
        )
    lines.append("  If the button cannot be used, the owner mints a phrase instead:")
    for scope in denied:
        minutes = 15 if scope == SCOPE_PROD else 60
        lines.append(f"    flowos grant mint {scope} {minutes} --session {session}")
    lines.append(
        "  and pastes the printed line (it starts `grant:`) into this chat; it is good for about two minutes and one use."
    )
    lines.append(
        "  A grant does not widen AGENTS.md → Forbidden Without Explicit Approval."
    )
    return "\n".join(lines)


def main():
    try:
        payload = json.load(sys.stdin)
    except Exception:
        return 0
    if not isinstance(payload, dict) or payload.get("tool_name") not in (None, "Bash"):
        return 0
    command = (payload.get("tool_input") or {}).get("command")
    if not isinstance(command, str) or not command.strip():
        return 0
    session = str(payload.get("session_id") or "").strip()

    try:
        needed = analyse(command)
    except ValueError:
        if re.search(r"\b(ssh|scp|sftp|rsync)\b", command):
            print(
                json.dumps(
                    {
                        "hookSpecificOutput": {
                            "hookEventName": "PreToolUse",
                            "additionalContext": "grant-check: this command could not be read, so an ssh grant was NOT verified.",
                        }
                    }
                )
            )
        return 0
    if not needed:
        return 0
    if not session:
        notes = ["no session id in the hook payload"]
        denied = []
    else:
        notes, denied = [], []
        for scope in needed:
            verdict = ask(scope, session)
            if verdict[0] == "granted":
                log(scope, "granted", session)
            elif verdict[0] == "denied":
                log(scope, "denied", session)
                denied.append(scope)
            else:
                log(scope, "unknown", session)
                notes.append(f"{scope}: {verdict[1]}")
    if denied:
        print(refusal(denied, session), file=sys.stderr)
        return 2
    if notes:
        text = (
            "grant-check could not verify a grant ("
            + "; ".join(notes)
            + "). The ssh was NOT refused, and NOT checked."
        )
        print(
            json.dumps(
                {
                    "hookSpecificOutput": {
                        "hookEventName": "PreToolUse",
                        "additionalContext": text,
                    }
                }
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
