"""Read a Bash command the way a guard needs to: as the simple commands it runs (flowos-ops#3059).

`secret-guard.py` and `danger-guard.py` both have to answer «which program runs, with which operands», through `env`/`sudo`/`timeout`
wrappers, command substitutions (`GH_TOKEN=$(cat …) gh …`), `bash -c '…'`, pipes, `&&` chains and lines. A permission rule is a PREFIX match and
sees none of that. The tokeniser is `shlex` with punctuation characters, so a quoted string stays ONE token (a commit message that says «don't
cat .env» is text, not a command) while `( ) ; | & < >` outside quotes split commands.

`commands(text)` -> a list of `Command(words, reads, scope)`: `words[0]` is the program (its basename), after leading assignments and wrappers are removed;
`reads` are the files a `< path` redirect feeds in; `scope` names the subshells around the command, outermost first. Heuristic, stated as one: a word built at run time (`"$DIR"`, a variable that is not `$HOME`) is
one opaque word, and `eval`, a script file and `xargs` are not read.
"""

import os
import re
import shlex
from dataclasses import dataclass, field

WRAPPERS = {
    "sudo", "command", "nohup", "time", "exec", "nice", "ionice", "env",
    "timeout", "stdbuf", "setsid", "builtin",
}  # fmt: skip
_HEREDOC = re.compile(r"<<-?\s*(['\"]?)(\w+)\1([^\n]*)\n.*?\n\s*\2\b", re.S)
_ASSIGN = re.compile(r"^[A-Za-z_]\w*=")
_SEPARATORS = {";", "&&", "||", "|", "|&", "&", "(", ")", "\n"}
_SHELLS = {"bash", "sh", "zsh", "dash", "ksh"}


@dataclass
class Command:
    words: list
    reads: list = field(default_factory=list)
    scope: tuple = ()

    @property
    def verb(self):
        return os.path.basename(self.words[0]) if self.words else ""

    @property
    def args(self):
        return self.words[1:]


def strip_heredocs(text):
    """The bodies go; what follows the opener on its own line (`<<EOF > f && git push`) stays."""
    return _HEREDOC.sub(lambda m: "<<heredoc" + m.group(3), text)


def _lines_to_separators(text):
    """An unquoted newline ends a command, `\\` + newline joins lines, and a comment is dropped.

    shlex reads a newline as a space, so a command on a second line was read as operands of the first and
    no guard saw it (flowos-ops#3505).
    """
    out, quote, i = [], "", 0
    while i < len(text):
        ch = text[i]
        if ch == "\\" and quote != "'" and i + 1 < len(text):
            if text[i + 1] != "\n":
                out.append(text[i : i + 2])
            i += 2
            continue
        if quote:
            quote = "" if ch == quote else quote
        elif ch in "'\"":
            quote = ch
        elif ch == "\n":
            ch = " ; "
        elif ch == "#" and (i == 0 or text[i - 1] in " \t\n;&|()"):
            end = text.find("\n", i)
            i = len(text) if end < 0 else end
            continue
        out.append(ch)
        i += 1
    return "".join(out)


_FD_REDIRECT = re.compile(r"(^|\s)\d+(?=[<>])")


def _strip_fd_prefix(text):
    """`2>&1`, `2> f`, `1>f`: the file-descriptor number is part of the redirect, not an argument (flowos-ops#3178)."""
    return _FD_REDIRECT.sub(r"\1", text)


def _tokens(text):
    lex = shlex.shlex(text, posix=True, punctuation_chars=True)
    lex.whitespace_split = True
    lex.commenters = ""
    return list(lex)


def _unwrap(words):
    """Drop leading assignments and wrappers (and the `timeout 5` / `env -i` operands that follow them)."""
    i = 0
    while i < len(words):
        w = words[i]
        if _ASSIGN.match(w) or w in WRAPPERS:
            if (
                w == "timeout"
                and i + 1 < len(words)
                and re.match(r"^\d+[smhd]?$", words[i + 1])
            ):
                i += 1
            elif (
                w in ("sudo", "env", "nice", "ionice")
                and i + 1 < len(words)
                and words[i + 1].startswith("-")
            ):
                i += 1
            i += 1
            continue
        break
    return words[i:]


def commands(text, _depth=0):
    """The simple commands of `text`, `bash -c '…'` strings included (to a depth of three)."""
    readable = _strip_fd_prefix(_lines_to_separators(strip_heredocs(text)))
    try:
        tokens = _tokens(readable)
    except ValueError:
        tokens = readable.split()
    result, current, reads = [], [], []
    redirect = None
    scope, opened = [], 0

    def flush():
        nonlocal current, reads
        words = _unwrap(current)
        if words or reads:
            result.append(Command(words, reads, tuple(scope)))
        current, reads = [], []

    for tok in tokens:
        if redirect is not None:
            if redirect == "<":
                reads.append(tok)
            redirect = None
            continue
        if tok in _SEPARATORS or (set(tok) <= set(";&|()") and tok):
            flush()
            for ch in tok:
                if ch == "(":
                    opened += 1
                    scope.append(opened)
                elif ch == ")" and scope:
                    scope.pop()
        elif tok in ("<", ">", ">>", ">|", "<>", "<<<", "&>", "&>>", ">&", "2>", "2>>"):
            redirect = "<" if tok in ("<", "<<<") else ">"
        else:
            current.append(tok)
    flush()

    if _depth < 3:
        for command in list(result):
            if command.verb in _SHELLS:
                for i, arg in enumerate(command.args):
                    if arg == "-c" or (
                        arg.startswith("-") and not arg.startswith("--") and "c" in arg
                    ):
                        if i + 1 < len(command.args):
                            inner = commands(command.args[i + 1], _depth + 1)
                            for n in inner:
                                n.scope = (*command.scope, f"sh{len(result)}", *n.scope)
                            result.extend(inner)
                        break
    return result
