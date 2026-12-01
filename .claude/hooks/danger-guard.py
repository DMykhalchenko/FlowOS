#!/usr/bin/env python3
"""PreToolUse(Bash) — commands that destroy work or history are refused, branch-aware (flowos-ops#3059).

`permissions.deny` matches a command PREFIX: `rm -rf *` is denied, `env rm -rf x`, `bash -c 'rm -rf x'` and `find x -delete` are not, and `git reset --hard`,
`git clean -f`, `git checkout -- .`, `git branch -D`, a force-push of someone else's branch and `gh repo delete` were not guarded at all. This reads the command with
`shell_segments.py` (wrappers, substitutions and `bash -c` strings included) and refuses the destructive forms below. Idea source: `block-dangerous-commands` and
`git-safety` of karanb192/claude-code-hooks (MIT), ported to Python.

What is refused (the safe form named in the message):
  git reset --hard            on a protected branch, or when the working tree has changes (they would be lost); a clean tree on a feature branch passes
  git clean -f / -d / -x      always (`git clean -n` first); a dry run passes; `git clean -f -- <one untracked file>` passes when a dry run lists exactly it
  git checkout -- . / .       when the tree has changes; same for `git restore .` and `git restore --worktree`/`-s … .`
  git push --force / -f / +   anywhere (use --force-with-lease); --force-with-lease only onto the CURRENT non-protected branch — own feature branch stays allowed
  git push … main|master|release/*  with any force, and `--delete main`, `:main`
  git branch -D               a protected or the current branch always; another branch when it has commits that exist on no remote AND its PR is not merged
  gh repo delete, gh api -X DELETE repos/…
  rm -r / -R / --recursive    outside /tmp, $TMPDIR, `.tmp/`, a scratchpad and build output (bin, obj, node_modules, TestResults, …); `/`, `~`, `.`, `..`, `*` always
  find … -delete             outside those places
  mkfs, dd of=/dev/…, chmod/chown -R on / or ~

Protected branches: main, master, release/*. Override for a genuine exception: a leading `FLOWOS_DANGER_GUARD_OFF=1` on the command (logged). Fail-open when the repo
cannot be read (no git, a timeout): the message names what could not be measured and the command passes.
"""

import fnmatch
import json
import os
import re
import subprocess
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import shell_segments  # noqa: E402

HOOK_NAME = "flowos-danger-guard"
OVERRIDE_ENV = "FLOWOS_DANGER_GUARD_OFF"
PROTECTED = ("main", "master", "release/*")
BUILD_DIRS = {
    "bin",
    "obj",
    "node_modules",
    "TestResults",
    "__pycache__",
    "dist",
    ".next",
    "playwright-report",
    ".pytest_cache",
    ".nuget",
}


def log_override(what):
    try:
        d = os.path.join(os.environ.get("TMPDIR", "/tmp"), HOOK_NAME)
        os.makedirs(d, exist_ok=True)
        with open(os.path.join(d, "override.log"), "a", encoding="utf-8") as fh:
            fh.write(f"{what}\n")
    except OSError:
        pass


def is_protected(branch):
    return any(fnmatch.fnmatch(branch, p) for p in PROTECTED)


def git(args, cwd, timeout=3):
    """stdout of a git call, or None when it could not be measured."""
    try:
        out = subprocess.run(
            ["git", *args], cwd=cwd, capture_output=True, text=True, timeout=timeout
        )
        return out.stdout.strip() if out.returncode == 0 else None
    except Exception:
        return None


def current_branch(cwd):
    return git(["rev-parse", "--abbrev-ref", "HEAD"], cwd)


def dirty(cwd):
    out = git(["status", "--porcelain"], cwd)
    return None if out is None else bool(out)


def safe_rm_target(path, cwd, root):
    p = os.path.normpath(
        os.path.join(
            cwd, os.path.expanduser(path.replace("$HOME", "~").replace("${HOME}", "~"))
        )
    )
    if path in ("/", "~", ".", "..", "*", "./*", "~/*", "/*") or p in (
        "/",
        os.path.expanduser("~"),
    ):
        return False
    tmp = os.environ.get("TMPDIR", "/tmp")
    if any(
        p == r or p.startswith(r.rstrip("/") + "/") for r in ("/tmp", "/var/tmp", tmp)
    ):
        return True
    rel = os.path.relpath(p, root).replace(os.sep, "/") if root else ""
    parts = set(rel.split("/")) if not rel.startswith("..") else set()
    return (
        rel.startswith(".tmp/")
        or rel == ".tmp"
        or bool(parts & BUILD_DIRS)
        or bool(set(p.split("/")) & BUILD_DIRS)
    )


def _git_parts(c):
    """(subcommand, args) of a `git` command, past `-C dir` / `-c k=v` / other flags."""
    skip, sub, args = False, None, []
    for w in c.args:
        if skip:
            skip = False
        elif w in ("-C", "-c", "--git-dir", "--work-tree"):
            skip = True
        elif sub is None and not w.startswith("-"):
            sub = w
        elif sub is not None:
            args.append(w)
    return sub, args


def _c_dir(c, cwd):
    for i, w in enumerate(c.args):
        if w == "-C" and i + 1 < len(c.args):
            return os.path.normpath(os.path.join(cwd, c.args[i + 1]))
    return cwd


def clean_one_untracked_file(args, where):
    """`git clean -f -- <path>` for exactly ONE untracked regular file: no glob, no directory, no -d/-x, and a dry run that lists that path and nothing else (flowos-ops#3115)."""
    if "--" not in args:
        return False
    cut = args.index("--")
    before, after = args[:cut], args[cut + 1 :]
    if len(after) != 1 or not all(
        re.fullmatch(r"-[fq]+|--force|--quiet", f) for f in before
    ):
        return False
    path = after[0]
    if not path or any(ch in path for ch in "*?[]{}") or path.endswith(("/", os.sep)):
        return False
    target = os.path.join(where, path)
    if not os.path.isfile(target) or os.path.islink(target):
        return False
    listed = git(["clean", "-n", "--", path], where)
    if listed is None:
        return False
    lines = listed.splitlines()
    want = os.path.normpath(os.path.relpath(target, where))
    return (
        len(lines) == 1
        and lines[0].startswith("Would remove ")
        and os.path.normpath(lines[0][len("Would remove ") :]) == want
    )


def git_verdict(c, cwd):
    sub, args = _git_parts(c)
    where = _c_dir(c, cwd)
    flags = [a for a in args if a.startswith("-")]
    operands = [a for a in args if not a.startswith("-")]
    if sub == "reset" and "--hard" in args:
        branch = current_branch(where)
        if branch and is_protected(branch):
            return f"git reset --hard on the protected branch {branch}: it discards its history. Use a feature branch."
        state = dirty(where)
        if state:
            return "git reset --hard with uncommitted changes in the tree: they would be lost. `git stash` first, or `git reset --hard` on a clean tree."
    if (
        sub == "clean"
        and any(re.match(r"^-[a-zA-Z]*[fdxX]", f) or f == "--force" for f in flags)
        and not any(
            f in ("-n", "--dry-run") or re.match(r"^-[a-zA-Z]*n", f) for f in flags
        )
        and not clean_one_untracked_file(args, where)
    ):
        return (
            "git clean -f deletes untracked files for good. To delete ONE untracked file, name it: `git clean -f -- <that exact path>` "
            "(one file, no glob, no directory; `git clean -n -- <path>` must list exactly it). For anything wider, `git clean -n` shows "
            "what is there and the user removes it by name."
        )
    if (
        sub == "checkout"
        and (
            "--" in args
            and operands[-1:] in (["."], [":/"], ["*"])
            or operands == ["."]
        )
    ) or (sub == "restore" and operands[-1:] in (["."], [":/"], ["*"])):
        if dirty(where):
            return f"git {sub} . throws away every uncommitted change in the tree. `git stash`, or restore the one file you mean."
    if sub == "branch" and any(
        f in ("-D",) or (f.startswith("-") and not f.startswith("--") and "D" in f)
        for f in flags
    ):
        current = current_branch(where)
        for name in operands:
            if is_protected(name) or name == current:
                return f"git branch -D {name}: that is {'a protected' if is_protected(name) else 'the current'} branch."
            local_only = git(
                ["log", name, "--not", "--remotes", "--oneline", "-1"], where
            )
            if local_only:
                merged = _pr_merged(name, where)
                if merged is not True:
                    return f"git branch -D {name} would lose commits that exist on no remote{'' if merged is False else ' (its PR could not be read)'}. Push it, or use `git branch -d`."
    if sub == "push":
        return push_verdict(args, flags, operands, where)
    return None


def _pr_merged(branch, cwd):
    out = None
    try:
        r = subprocess.run(
            ["gh", "pr", "list", "--head", branch, "--state", "merged", "--json", "number", "--jq", "length"],
            cwd=cwd, capture_output=True, text=True, timeout=8,
        )  # fmt: skip
        out = r.stdout.strip() if r.returncode == 0 else None
    except Exception:
        return None
    return None if out is None else out not in ("", "0")


def push_verdict(args, flags, operands, where):
    plain = [
        f
        for f in flags
        if f in ("--force", "-f")
        or re.match(r"^-[a-zA-Z]*f", f)
        and not f.startswith("--")
    ]
    lease = [f for f in flags if f.startswith("--force-with-lease")]
    plus = [o for o in operands[1:] if o.startswith("+")]
    delete = (
        "--delete" in flags
        or "-d" in flags
        or any(o.startswith(":") for o in operands[1:])
    )
    targets = []
    for ref in operands[1:]:
        ref = ref.lstrip("+")
        dst = ref.split(":", 1)[1] if ":" in ref else ref
        if dst == "HEAD" or dst == "":
            dst = current_branch(where) or ""
        targets.append(dst.removeprefix("refs/heads/"))
    if not targets and len(operands) <= 1:
        branch = current_branch(where)
        targets = [branch] if branch else []
    forced = bool(plain or lease or plus)
    for t in targets:
        if t and is_protected(t) and (forced or delete):
            return f"git push {'--delete' if delete else 'with force'} onto the protected branch {t}."
    if plain or plus:
        return "git push --force (or +refspec) overwrites the remote branch without checking it. Use --force-with-lease on your own feature branch."
    if lease:
        current = current_branch(where)
        for t in targets:
            if current and t and t != current:
                return f"git push --force-with-lease onto {t}, which is not the checked-out branch ({current}): only your own branch."
    return None


def rm_verdict(c, cwd, root):
    recursive = any(
        a in ("-r", "-R", "--recursive")
        or (a.startswith("-") and not a.startswith("--") and re.search(r"[rR]", a))
        for a in c.args
    )
    if not recursive:
        return None
    for tok in [a for a in c.args if not a.startswith("-")]:
        if not safe_rm_target(tok, cwd, root):
            return f"rm -r on {tok}: outside /tmp, $TMPDIR, .tmp/ and build output. Name the files, or use `git clean -n` to see what is untracked."
    return None


def other_verdict(c, cwd, root):
    verb = c.verb
    if verb == "gh" and c.args[:2] == ["repo", "delete"]:
        return "gh repo delete removes a repository."
    if verb == "gh" and c.args[:1] == ["api"]:
        text = " ".join(c.args)
        if re.search(r"(?:-X|--method)[ =]DELETE", text) and re.search(
            r"\brepos/[^/\s]+/[^/\s]+\s*$|\brepos/[^/\s]+/[^/\s]+(?:/(?:git/refs|branches|releases))",
            text,
        ):
            return "gh api -X DELETE on a repository, a ref, a branch or a release."
    if verb == "find" and "-delete" in c.args:
        roots = [a for a in c.args if not a.startswith("-")][:1]
        if roots and not safe_rm_target(roots[0], cwd, root):
            return f"find {roots[0]} … -delete outside /tmp, .tmp/ and build output."
    if verb.startswith("mkfs"):
        return "mkfs formats a device."
    if verb == "dd" and any(a.startswith("of=/dev/") for a in c.args):
        return "dd onto a device."
    if (
        verb in ("chmod", "chown")
        and "-R" in c.args
        and any(a in ("/", "~", "$HOME") for a in c.args)
    ):
        return f"{verb} -R on / or the home directory."
    return None


def verdict(command, cwd, root):
    for c in shell_segments.commands(command):
        if c.verb == "git":
            msg = git_verdict(c, cwd)
        elif c.verb == "rm":
            msg = rm_verdict(c, cwd, root)
        else:
            msg = other_verdict(c, cwd, root)
        if msg:
            return msg
    return None


def main():
    try:
        payload = json.load(sys.stdin)
    except Exception:
        return 0
    if not isinstance(payload, dict):
        return 0
    command = (payload.get("tool_input") or {}).get("command")
    if not isinstance(command, str):
        return 0
    root = os.environ.get("CLAUDE_PROJECT_DIR") or os.getcwd()
    cwd = str(payload.get("cwd") or root)
    try:
        msg = verdict(command, cwd, root)
    except Exception:
        return 0
    if not msg:
        return 0
    if os.environ.get(OVERRIDE_ENV) == "1" or re.match(
        rf"^\s*(?:\w+=\S*\s+)*{OVERRIDE_ENV}=1\s", command
    ):
        log_override(f"{msg[:60]} :: {command[:80]}")
        return 0
    sys.stderr.write(
        f"danger-guard: {msg} (flowos-ops#3059). Genuine exception: a leading `{OVERRIDE_ENV}=1` on the command (logged).\n"
    )
    return 2


if __name__ == "__main__":
    try:
        sys.exit(main())
    except SystemExit:
        raise
    except BaseException:
        sys.exit(0)
