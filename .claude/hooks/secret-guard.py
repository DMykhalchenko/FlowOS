#!/usr/bin/env python3
"""PreToolUse(Read|Grep|Bash) — tokens, keys and credential files are not read or sent anywhere by an agent (flowos-ops#3059).

`permissions.deny` blocks `Read(.env)` and a few paths, and a permission rule is a PREFIX match: `cat .env` through Bash, `GH_TOKEN=$(cat
~/.flowos/tokens/x.pat) gh …`, `bash -c 'cat ~/.ssh/id_rsa'` and `curl -d @~/.aws/credentials` all pass it. This reads the command the way a shell
does (`shell_segments.py`) and refuses a program that READS or SENDS a protected path. Idea source: `protect-secrets` of karanb192/claude-code-hooks
(MIT), ported to Python with the FlowOS paths added.

Protected (when named, by literal path, `~`/`$HOME`, `..` or a glob the shell would expand — expanded against the real filesystem):
  .env and .env.* (not .env.example/.sample/.template/.dist), the repo's `secrets/`, ~/.ssh (not *.pub), ~/.aws, ~/.config/gh, ~/.gnupg, ~/.kube/config,
  ~/.docker/config.json, ~/.npmrc, ~/.pypirc, ~/.netrc, ~/.git-credentials, ~/.config/sops/age, /run/age, ~/.flowos/tokens and the *.pat / review-token files
  there,
  the credential files of ~/.flowos (cf-access, stand-secret*, daemon-token.txt, package-read, the *-token files; flowos-ops#3143),
  ~/.config/flowos/grant-secret, and any *.pem / *.key / *.p12 / *.pfx / *.kdbx / id_rsa / id_ed25519 / id_ecdsa.

A READ is a reader program (cat, head, grep, sed, awk, base64, xxd, strings, tar, …), a copy or transfer (cp, mv, scp, rsync, curl, wget, nc, dd), an
editor, `source`, a `< path` redirect, a `find … -exec` over it, or an interpreter whose `-c`/`-e` text names the path. Listing a directory, `stat`,
`test -f`, and `ssh -i <key>` (the key is used, not read) pass. The Read tool and the Grep tool's `path`/`glob` are checked by path.

Refusal: exit 2 with the reason and, where one exists, the way to do the same thing without the secret (`flowos pr review` finds its own credential). Override for
a genuine exception: a leading `FLOWOS_SECRET_GUARD_OFF=1` on the Bash command — logged, and NOT a barrier against an agent that wants it (the command is the
agent's); the barrier is that it is visible. Fail-open on a payload or a bug it cannot read. Limits: a path built at run time, `eval`, a script file and
`xargs` are not seen.
"""

import fnmatch
import glob as globmod
import json
import os
import re
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import shell_segments  # noqa: E402

HOOK_NAME = "flowos-secret-guard"
OVERRIDE_ENV = "FLOWOS_SECRET_GUARD_OFF"

HOME_PROTECTED = (
    ".ssh/", ".aws/", ".config/gh/", ".gnupg/", ".config/sops/age/",
    ".flowos/tokens/", ".config/flowos/grant-secret", ".flowos/review-token",
    ".kube/config", ".docker/config.json", ".npmrc", ".pypirc", ".netrc", ".git-credentials",
    # flowos-ops#3143: the files of ~/.flowos that are credentials but sit outside tokens/ (the list is docs/process/github-identities-and-tokens.md §3.3).
    ".flowos/cf-access", ".flowos/cf_service_token_verify.txt", ".flowos/stand-secret", ".flowos/stand-secret-local",
    ".flowos/daemon-token.txt", ".flowos/package-read", ".flowos/community_bot", ".flowos/dast-headers",
    ".flowos/healthchecks-ro-token", ".flowos/healthcheks-token", ".flowos/ping-token",
)  # fmt: skip
SAFE_SUFFIXES = (".pub", ".example", ".sample", ".template", ".dist")
KEY_SUFFIXES = (".pem", ".key", ".p12", ".pfx", ".kdbx")
KEY_NAMES = ("id_rsa", "id_ed25519", "id_ecdsa", "id_dsa")

READERS = {
    "cat", "tac", "head", "tail", "less", "more", "bat", "nl", "od", "xxd", "hexdump", "strings", "base64", "openssl",
    "grep", "egrep", "fgrep", "rg", "ag", "ack", "awk", "gawk", "sed", "cut", "sort", "uniq", "tr", "diff", "cmp", "comm",
    "paste", "fold", "fmt", "column", "jq", "yq", "vi", "vim", "nvim", "nano", "emacs", "view", "source", ".",
    "cp", "mv", "install", "rsync", "scp", "sftp", "tar", "zip", "gzip", "bzip2", "xz", "7z", "curl", "wget", "nc", "ncat",
    "socat", "dd", "tee", "gpg", "age", "python", "python3", "node", "perl", "ruby", "pwsh", "php",
}  # fmt: skip
INTERPRETERS = {"python", "python3", "node", "perl", "ruby", "pwsh", "php"}

ALTERNATIVES = (
    "A FlowOS credential is used through the tool that owns it (`flowos pr review` finds its own review credential; `flowos grant request` asks the owner), "
    "never by reading the file. To learn a credential file's SHAPE, count it (`wc -l`, `wc -c`) — a mask written for the shape you expect (`sed 's/[:=].*/…/'`) prints the whole secret when the file has another one. "
    "To USE a value, read it into a variable inside the command that uses it (`read -r id secret < file`) and never print it; that read is the owner's call, so it carries the leading override below."
)


def log_override(what):
    try:
        d = os.path.join(os.environ.get("TMPDIR", "/tmp"), HOOK_NAME)
        os.makedirs(d, exist_ok=True)
        with open(os.path.join(d, "override.log"), "a", encoding="utf-8") as fh:
            fh.write(f"{what}\n")
    except OSError:
        pass


def _expand(path, cwd):
    home = os.path.expanduser("~")
    p = path.replace("${HOME}", home).replace("$HOME", home)
    if p.startswith("~"):
        p = os.path.expanduser(p)
    return os.path.normpath(p if os.path.isabs(p) else os.path.join(cwd, p))


def _home_vars(path):
    home = os.path.expanduser("~")
    return path.replace("${HOME}", home).replace("$HOME", home)


def is_secret_path(path, cwd, root):
    path = _home_vars(path or "")
    if not path or path.startswith("-") or "$" in path or "`" in path:
        return False
    full = _expand(path, cwd)
    base = os.path.basename(full)
    if base.endswith(SAFE_SUFFIXES):
        return False
    home = os.path.expanduser("~")
    rel_home = (
        os.path.relpath(full, home).replace(os.sep, "/")
        if full.startswith(home)
        else ""
    )
    if rel_home:
        for prefix in HOME_PROTECTED:
            if (
                rel_home == prefix.rstrip("/")
                or rel_home.startswith(prefix.rstrip("/") + "/")
                or (not prefix.endswith("/") and rel_home == prefix)
            ):
                return True
        if rel_home.startswith(".flowos/") and base.endswith(".pat"):
            return True
    if full == "/run/age" or full.startswith("/run/age/"):
        return True
    if base == ".env" or (
        base.startswith(".env.") and not base.endswith(SAFE_SUFFIXES)
    ):
        return True
    if (
        base.endswith(KEY_SUFFIXES)
        or base in KEY_NAMES
        or any(base.startswith(n) and not base.endswith(".pub") for n in KEY_NAMES)
    ):
        return True
    rel_root = os.path.relpath(full, root).replace(os.sep, "/") if root else ""
    return rel_root == "secrets" or rel_root.startswith("secrets/")


def _candidates(token):
    """The paths a token may carry: itself, and the parts of `--file=path`, `@path`, `in=path`, `host:path`."""
    parts = [token] + [p for p in re.split(r"[=@,:]", token) if p and p != token]
    return parts[:6]


def token_hits(token, cwd, root):
    for cand in _candidates(_home_vars(token)):
        if any(ch in cand for ch in "*?[") and "$" not in cand:
            try:
                for match in globmod.glob(os.path.expanduser(cand))[:50]:
                    if is_secret_path(match, cwd, root):
                        return match
            except Exception:
                pass
            # a pattern that names the family but matches nothing yet (`.env*`) is still the family
            if fnmatch.fnmatch(".env", os.path.basename(cand)) or os.path.basename(
                cand
            ).startswith(".env"):
                return cand
        if is_secret_path(cand, cwd, root):
            return cand
    return None


def bash_hit(command, cwd, root):
    """(program, path) of the first command that reads or sends a protected path, else None."""
    for c in shell_segments.commands(command):
        for path in c.reads:
            if token_hits(path, cwd, root):
                return "a `<` redirect", path
        verb = c.verb
        if verb == "find" and ("-exec" in c.args or "-execdir" in c.args):
            for tok in c.args:
                if token_hits(tok, cwd, root):
                    return "find -exec", tok
        if verb not in READERS:
            continue
        if verb in INTERPRETERS:
            script = " ".join(a for a in c.args if not a.startswith("-"))
            for m in re.finditer(r"""['"]?((?:~|\$HOME|/)[^\s'"),;]*)""", script):
                if token_hits(m.group(1), cwd, root):
                    return verb, m.group(1)
            for a in c.args:
                if token_hits(a, cwd, root):
                    return verb, a
            continue
        for tok in c.args:
            hit = token_hits(tok, cwd, root)
            if hit:
                return verb, hit
    return None


def refusal(program, path):
    return (
        f"secret-guard: `{program}` would read or send {path}, a credential or key file (flowos-ops#3059). {ALTERNATIVES} "
        f"If the OWNER asked for exactly this, a leading `{OVERRIDE_ENV}=1` on the command passes it (logged)."
    )


def main():
    try:
        payload = json.load(sys.stdin)
    except Exception:
        return 0
    if not isinstance(payload, dict):
        return 0
    tool = payload.get("tool_name")
    ti = payload.get("tool_input") or {}
    root = os.environ.get("CLAUDE_PROJECT_DIR") or os.getcwd()
    cwd = str(payload.get("cwd") or root)
    try:
        if tool == "Read":
            path = ti.get("file_path") or ""
            if is_secret_path(path, cwd, root):
                sys.stderr.write(refusal("Read", path) + "\n")
                return 2
        elif tool == "Grep":
            for key in ("path", "glob"):
                hit = (
                    token_hits(str(ti.get(key) or ""), cwd, root)
                    if ti.get(key)
                    else None
                )
                if hit:
                    sys.stderr.write(refusal("Grep", hit) + "\n")
                    return 2
        elif tool == "Bash":
            command = ti.get("command")
            if not isinstance(command, str):
                return 0
            if os.environ.get(OVERRIDE_ENV) == "1" or re.match(
                rf"^\s*(?:\w+=\S*\s+)*{OVERRIDE_ENV}=1\s", command
            ):
                if bash_hit(command, cwd, root):
                    log_override(f"bash {command[:80]}")
                return 0
            hit = bash_hit(command, cwd, root)
            if hit:
                sys.stderr.write(refusal(*hit) + "\n")
                return 2
    except Exception:
        return 0
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except SystemExit:
        raise
    except BaseException:
        sys.exit(0)
