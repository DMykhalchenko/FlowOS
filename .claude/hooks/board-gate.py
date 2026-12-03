#!/usr/bin/env python3
"""Board gate — the approved board is VIEWED before UI work starts, and a UI PR proves it (#8412).

`AGENTS.md` → *Before any UI change — board-index hard gate* was a sentence an agent could skip; the
board comparison is the step most often left to the end or left out. Three modes, one file:

  --record-read   PostToolUse(Read|Bash). Records which `docs/ui/redesign/canvas/*.html` boards and
                  whether `board-index.md` this session opened (a Read, or a `cat`/`sed` through
                  Bash — the same operand extraction `hook_readback` uses), and which
                  `нет доски: …` chat lines it sent. Synchronous on purpose: the next tool call may
                  be the Edit this state gates, so a fire-and-forget write would race it.
  (default)       PreToolUse(Edit|Write|NotebookEdit). A `src/Web/**` UI file (.razor, .razor.css,
                  .css, .js) is refused until the session opened a board the index names for the
                  route or component it belongs to, or sent the `нет доски:` line for it.
  --bash-gate     PreToolUse(Bash). The default gate sees Edit/Write only, so a `python3`/`sed -i`/`tee`/
                  redirect/`cp`/`mv` write under `src/Web/**` passed it untouched (#8889). A Bash command
                  that writes a UI file by a literal path gets the same verdict as an Edit of it.
  --pr-gate       PreToolUse(Bash). `flowos issue finish` / `flowos pr open` for a branch that
                  touches such a file is refused unless the body carries a `Board:` line and a
                  `Table:` line per touched route that matches the live #8226 row. A token-wide change names its
                  board once, `Board: <boards> · global`, with no `Table:` (flowos-ops#2585); the
                  board must be one board-index.md lists.

Resolution is the index's, not `flowos canon`'s (that still points at the old mockups): this file
parses `docs/ui/redesign/board-index.md`, whose route and component tables have a stable shape.

State lives in the session's scratch directory ($TMPDIR/flowos-board-gate/<session>.json), never in
the repo, and a new session starts empty on purpose — a board someone else opened proves nothing
about you.

Override for a genuine exception: FLOWOS_BOARD_GATE_OFF=1 (in the session environment for an edit,
or as a leading assignment on the flowos command), logged to override.log beside the state.

Fail-open on anything the gate itself cannot read (no index, unparseable payload): a guard that
wedges legitimate work gets switched off. The one exception is the PR gate's #8226 read, where
"could not read the table" is refused and says so — unknown is not a claim (AGENTS.md → Evidence).
"""

import json
import os
import re
import shlex
import subprocess
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import hook_readback as rb  # noqa: E402

HOOK_NAME = "board-gate"
OVERRIDE_ENV = "FLOWOS_BOARD_GATE_OFF"
INDEX = "docs/ui/redesign/board-index.md"
CANVAS = "docs/ui/redesign/canvas/"
TABLE_ISSUE = 8226
NO_BOARD = "нет доски"
ROUTE_BOARDS = "Маршруты:"
UI_SUFFIXES = (".razor", ".razor.css", ".css", ".js")
STATE_RE = re.compile(r"^(сверяется|совпадает|нет доски|—|дефект P\d #\d+)$")


def flowos_env():
    """The environment `flowos` is run in here: this hook parses its BOXED output, and flowos prints plain output by itself in an agent session (flowos-ops#2928), so the boxed form is asked for by name."""
    return {**os.environ, "FLOWOS_OUTPUT": "decorated"}


def is_ui_file(path):
    p = path.replace("\\", "/")
    return "src/Web/" in p and p.endswith(UI_SUFFIXES)


def norm_route(route):
    """`/me/event/{SlotId:guid}` and `/me/event/{SlotId}` are the same route, and so are `/s/{slug}` and
    `/s/{Slug}`: the #8226 table and the index spell a placeholder one way and the page's `@page` another,
    and ASP.NET route parameter names are case-insensitive (#8390)."""
    r = re.sub(
        r"\{([^}:]+)(?::[^}]*)?\}",
        lambda m: "{" + m.group(1).lower() + "}",
        route.strip(),
    )
    return r if r == "/" else r.rstrip("/")


def checkout_of(path, fallback):
    """The checkout that holds `path` — the nearest directory up from it with a `.git` (a directory in
    the main checkout, a file in a linked worktree) — or `fallback` when none is found.

    flowos-ops#3226: the index, the boards and the page's own `@page` were read under the project dir,
    which is the MAIN checkout. A session in a worktree on current main was refused «нет доски» for a
    route whose boards had merged, because the main checkout was parked on an older branch.
    """
    d = os.path.abspath(path)
    if not os.path.isdir(d):
        d = os.path.dirname(d)
    while True:
        if os.path.exists(os.path.join(d, ".git")):
            return d
        parent = os.path.dirname(d)
        if parent == d:
            return fallback
        d = parent


def parse_index(root):
    """{key: {"boards": [names], "no_board": bool}} for every route and component row."""
    try:
        with open(os.path.join(root, INDEX), encoding="utf-8") as fh:
            lines = fh.read().splitlines()
    except OSError:
        return None
    rows = {}
    for line in lines:
        m = re.match(r"^\|\s*`([^`]+)`\s*\|(.*)$", line)
        if not m:
            continue
        key = m.group(1)
        cells = [c.strip() for c in m.group(2).split("|")]
        boards = []
        for cell in cells[:3]:
            boards += re.findall(r"canvas/([A-Za-z0-9_]+)\.html", cell)
        note = cells[5] if len(cells) > 5 else ""
        if not key.startswith("/") and ROUTE_BOARDS in note:
            boards += re.findall(
                r"canvas/([A-Za-z0-9_]+)\.html", note.split(ROUTE_BOARDS, 1)[1]
            )
        key = norm_route(key) if key.startswith("/") else key
        rows[key] = {
            "boards": list(dict.fromkeys(boards)),
            "no_board": not boards and NO_BOARD in (cells[0] if cells else ""),
        }
    return rows


def page_routes(text):
    return [norm_route(r) for r in re.findall(r'@page\s+"([^"]+)"', text)]


def surface_of(root, fp, content=""):
    """(routes, stem) for a UI file; routes come from its (or its .razor sibling's) @page."""
    rel = fp.replace("\\", "/")
    stem = os.path.basename(rel)
    for suffix in (".razor.css", ".razor", ".css", ".js"):
        if stem.endswith(suffix):
            stem = stem[: -len(suffix)]
            break
    text = content
    if not text:
        sibling = (
            rel if rel.endswith(".razor") else re.sub(r"\.razor\.css$", ".razor", rel)
        )
        for cand in (sibling, os.path.join(root, sibling)):
            try:
                with open(cand, encoding="utf-8", errors="ignore") as fh:
                    text = fh.read()
                break
            except OSError:
                continue
    return page_routes(text), stem


def resolve_row(index, routes, stem):
    for route in routes:
        if route in index:
            return route, index[route]
    if stem in index:
        return stem, index[stem]
    return None, None


# ---------------------------------------------------------------------------
# State
# ---------------------------------------------------------------------------


def load_state(session):
    try:
        with open(rb.state_path(HOOK_NAME, session), encoding="utf-8") as fh:
            s = json.load(fh)
    except Exception:
        s = {}
    s = s if isinstance(s, dict) else {}
    boards = s.get("boards")
    lines = s.get("no_board_lines")
    return {
        "boards": [b for b in boards if isinstance(b, str)]
        if isinstance(boards, list)
        else [],
        "index": bool(s.get("index", False)),
        "no_board_lines": [x for x in lines if isinstance(x, str)]
        if isinstance(lines, list)
        else [],
    }


def save_state(session, state):
    path = rb.state_path(HOOK_NAME, session)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    tmp = path + ".tmp"
    with open(tmp, "w", encoding="utf-8") as fh:
        json.dump(state, fh)
    os.replace(tmp, path)


def log_override(what):
    try:
        d = rb.state_dir(HOOK_NAME)
        os.makedirs(d, exist_ok=True)
        with open(os.path.join(d, "override.log"), "a", encoding="utf-8") as fh:
            fh.write(f"{what}\n")
    except OSError:
        pass


# ---------------------------------------------------------------------------
# Mode 1 — record what the session opened
# ---------------------------------------------------------------------------


_WORKTREE_PREFIX = re.compile(r"^\.claude/worktrees/[^/]+/")


def record(payload, root):
    session = str(payload.get("session_id") or "")
    state = load_state(session)
    changed = False
    for rp in rb.read_paths_from_payload(payload, root):
        try:
            rel = os.path.relpath(rp, root).replace("\\", "/")
        except ValueError:
            continue
        rel = _WORKTREE_PREFIX.sub("", rel, count=1)
        if rel == INDEX and not state["index"]:
            state["index"], changed = True, True
        elif rel.startswith(CANVAS) and rel.endswith(".html"):
            name = os.path.basename(rel)[: -len(".html")]
            if name not in state["boards"]:
                state["boards"].append(name)
                changed = True
    command = (payload.get("tool_input") or {}).get("command")
    if isinstance(command, str) and "flowos" in command and NO_BOARD + ":" in command:
        for m in re.finditer(NO_BOARD + r":[^\n\"']*", command):
            state["no_board_lines"].append(m.group(0))
            changed = True
    if changed:
        save_state(session, state)


# ---------------------------------------------------------------------------
# Mode 2 — the edit gate
# ---------------------------------------------------------------------------


def edit_verdict(root, fp, content, state, index):
    """None to allow, or a refusal message."""
    routes, stem = surface_of(root, fp, content)
    key, row = resolve_row(index, routes, stem)
    if row is None:
        return None
    if row["no_board"]:
        needles = {n.lower() for n in [key, stem, *routes] if n}
        if any(n in line.lower() for line in state["no_board_lines"] for n in needles):
            return None
        return (
            f"board-gate: `{key}` has no approved board ({INDEX}: «{NO_BOARD}»). The agent does not "
            f"draw: send `flowos msg send '{NO_BOARD}: <screen> · <state> · <where in code>'` naming "
            f"`{key}`, take another slice, then this edit is unblocked (#8412)."
        )
    if not row["boards"]:
        # A row that names no board and is not «нет доски» (a redirect page: «своих досок нет»,
        # flowos-ops#2777) has nothing to open; refusing could never be satisfied.
        return None
    if any(b in state["boards"] for b in row["boards"]):
        return None
    names = ", ".join(f"{b}.html" for b in row["boards"])
    return (
        f"board-gate: {fp} belongs to `{key}`, and this session has not opened its approved board. "
        f"Open one of [{names}] in {CANVAS} with the Read tool — {INDEX} is the map — then edit. "
        f"Only a Read of the board counts: reading it through python or another script does not "
        f"register, and a restarted session starts with nothing opened, so boards read before the "
        f"restart must be opened again. The board is the only visual source (AGENTS.md → Before any "
        f"UI change). Genuine exception: {OVERRIDE_ENV}=1 (logged)."
    )


def edit_main(payload, root):
    ti = payload.get("tool_input") or {}
    fp = ti.get("file_path") or ti.get("notebook_path") or ""
    if not is_ui_file(fp):
        return 0
    if os.environ.get(OVERRIDE_ENV) == "1":
        log_override(f"edit {fp}")
        return 0
    if os.path.isabs(fp):
        root = checkout_of(fp, root)
    index = parse_index(root)
    if index is None:
        return 0
    content = ti.get("content") or ""
    rel = os.path.relpath(fp, root) if os.path.isabs(fp) else fp
    message = edit_verdict(
        root, rel, content, load_state(str(payload.get("session_id") or "")), index
    )
    if message:
        sys.stderr.write(message + "\n")
        return 2
    return 0


# ---------------------------------------------------------------------------
# Mode 2b — the same gate for a write made through Bash (#8889)
# ---------------------------------------------------------------------------

_UI_PATH = re.compile(
    r"""(?<![\w./-])((?:[\w./~-]*/)?src/Web/[^\s'"`;|&<>()]+?(?:\.razor\.css|\.razor|\.css|\.js))(?![\w.-])"""
)
_WRITE_MARKERS = re.compile(
    r"\bsed\b[^|;&\n]*\s-[A-Za-z]*i|\bperl\b[^|;&\n]*\s-[A-Za-z]*i|\btee\b|\b(?:cp|mv|install|rsync)\b"
    r"|\.write_text\(|\.write_bytes\(|\.write\(|open\([^)]*['\"](?:w|a|x|r\+)b?['\"]|\bwriteFile(?:Sync)?\b"
    r"|\bSet-Content\b|\bOut-File\b|\bAdd-Content\b"
)
_REDIRECT_TO = re.compile(r"(?<![0-9&])>>?\s*['\"]?([^\s'\"`;|&<>()]+)")


def bash_write_targets(command):
    """UI files under src/Web a Bash command writes by a literal path (heuristic, see the hooks rule)."""
    targets = []
    redirected = {m.group(1) for m in _REDIRECT_TO.finditer(command)}
    writes = bool(_WRITE_MARKERS.search(command))
    for m in _UI_PATH.finditer(command):
        path = m.group(1)
        if (writes or path in redirected) and is_ui_file(path) and path not in targets:
            targets.append(path)
    return targets


def bash_main(payload, root):
    command = (payload.get("tool_input") or {}).get("command")
    if not isinstance(command, str):
        return 0
    targets = bash_write_targets(command)
    if not targets:
        return 0
    if os.environ.get(OVERRIDE_ENV) == "1" or re.match(
        rf"^\s*{OVERRIDE_ENV}=1\s", command
    ):
        log_override(f"bash {command[:80]}")
        return 0
    state = load_state(str(payload.get("session_id") or ""))
    cwd = str(payload.get("cwd") or root)
    for fp in targets:
        # flowos-ops#3226: judged against the checkout the written file is in (see checkout_of).
        full = fp if os.path.isabs(fp) else os.path.join(cwd, fp)
        here = checkout_of(full, root)
        index = parse_index(here)
        if index is None:
            continue
        message = edit_verdict(here, os.path.relpath(full, here), "", state, index)
        if message:
            sys.stderr.write(
                message + " (a write through Bash is gated like an Edit, #8889)\n"
            )
            return 2
    return 0


# ---------------------------------------------------------------------------
# Mode 3 — the PR gate
# ---------------------------------------------------------------------------

_HEREDOC = re.compile(r"<<-?\s*(['\"]?)(\w+)\1\n(.*?)\n\s*\2\b", re.S)


def pr_command(command):
    """The flowos tokens of an `issue finish` / `pr open` call, or None."""
    for segment in re.split(r"&&|\|\||;|\n(?![^<]*<<)", command):
        try:
            tokens = shlex.split(segment.split("<<")[0], comments=True)
        except ValueError:
            continue
        while tokens and re.match(r"^[A-Za-z_][A-Za-z0-9_]*=", tokens[0]):
            tokens.pop(0)
        if len(tokens) >= 3 and os.path.basename(tokens[0]) == "flowos":
            if tokens[1:3] in (["issue", "finish"], ["pr", "open"]):
                # A help page is not an open (flowos-ops#2913). Compared as WHOLE tokens, so a body or a title
                # that merely says `--help` inside its quoted value is still one token and still gated.
                if any(t in ("--help", "-h", "-?") for t in tokens[3:]):
                    continue
                return tokens
    return None


class BodyFileMissing(Exception):
    """The command names a --body-file that does not exist yet (written in the same call, #2868)."""


def body_of(command, tokens, cwd):
    """The PR body text the command passes, or None when it cannot be read from the command."""
    for i, tok in enumerate(tokens):
        if tok.startswith("--body=") or tok.startswith("--body-file="):
            flag, _, val = tok.partition("=")
        elif tok in ("--body", "--body-file") and i + 1 < len(tokens):
            flag, val = tok, tokens[i + 1]
        else:
            continue
        if flag == "--body":
            return val
        path = val if os.path.isabs(val) else os.path.join(cwd, val)
        try:
            with open(path, encoding="utf-8") as fh:
                return fh.read()
        except FileNotFoundError:
            raise BodyFileMissing(val)
        except OSError:
            return None
    if "--body-stdin" in tokens:
        m = _HEREDOC.search(command)
        return m.group(3) if m else None
    return None


def base_of(tokens):
    """The PR's own base branch from `--base`, or `main` — a stacked layer's base is the layer below."""
    for i, tok in enumerate(tokens):
        if tok.startswith("--base="):
            return tok.partition("=")[2] or "main"
        if tok == "--base" and i + 1 < len(tokens):
            return tokens[i + 1]
    return "main"


def head_of(tokens):
    """The PR's head from `--branch`, or HEAD (the checked-out branch) when absent (#2868)."""
    for i, tok in enumerate(tokens):
        if tok.startswith("--branch="):
            return tok.partition("=")[2] or "HEAD"
        if tok == "--branch" and i + 1 < len(tokens):
            return tokens[i + 1]
    return "HEAD"


def changed_ui_files(cwd, base="main", head="HEAD"):
    for ref in (f"origin/{base}", base):
        try:
            out = subprocess.run(
                ["git", "diff", "--name-only", f"{ref}...{head}"],
                cwd=cwd,
                capture_output=True,
                text=True,
                timeout=20,
                check=True,
            ).stdout
        except Exception:
            continue
        return [f for f in out.splitlines() if is_ui_file(f)]
    return None


def parse_table(out):
    """{route: state} from the text `flowos issue get` printed for #8226.

    The CLI hard-wraps its box at 80 columns, so a row arrives split over several lines and
    sometimes at a `|`. Unwrap by joining everything and re-splitting at each row start. A wrap
    that falls between two words of a cell leaves a doubled space after the join («дефект P2  #9309»,
    #9318), so the state's whitespace is collapsed: the cell is the same text whichever column the
    wrap happened to land on.
    """
    joined = " ".join(out.split("\n"))
    rows = {}
    for chunk in re.split(r"(?=\|\s*`/)", joined):
        m = re.match(r"^\|\s*`([^`]+)`\s*\|(.*)$", chunk)
        if not m:
            continue
        cells = [c.strip() for c in m.group(2).split("|")]
        if len(cells) >= 4:
            rows[norm_route(m.group(1))] = " ".join(cells[3].split())
    return rows


def fetch_table(cwd):
    """{route: state} from the live #8226 body, read through flowos (not raw gh)."""
    out = subprocess.run(
        [
            "flowos",
            "issue",
            "get",
            str(TABLE_ISSUE),
            "--no-diagrams",
            "--no-context",
            "--no-related",
        ],
        cwd=cwd,
        capture_output=True,
        text=True,
        timeout=60,
        check=True,
        env=flowos_env(),
    ).stdout
    return parse_table(out)


def global_boards(value):
    """Board names of a `Board: <names> · global` line, or None when the line is not that form."""
    m = re.match(r"^(?:(.*?)\s*·\s*)?global\s*$", value, re.I)
    if not m:
        return None
    return [n for n in re.split(r"[,\s]+", m.group(1) or "") if n]


def global_verdict(root, names):
    if not names:
        return "board-gate: `Board: … · global` must name the board it was verified against (`Board: StatesLight, StatesDark · global`) (#2585)."
    try:
        with open(os.path.join(root, INDEX), encoding="utf-8") as fh:
            known = set(re.findall(r"canvas/([A-Za-z0-9_]+)\.html", fh.read()))
    except OSError:
        return f"board-gate: could not read {INDEX} to check the board named with `global`. Unknown is not a pass (#2585)."
    unknown = [n for n in names if re.sub(r"\.html$", "", n) not in known]
    if unknown:
        return f"board-gate: `global` names a board that {INDEX} does not list: {', '.join(unknown)} (#2585)."
    return None


# flowos-ops#3073: the rule the gate applies is a dash followed by a word of at least 3 non-space characters — `N/A - no pixel
# change` fails on «no», `N/A - pixel-free, tooling only` passes. The refusal used to say only «needs a reason», and agents
# retyped the same line. It also refuses the WHOLE Bash call, not just the body, which the next attempt has to know.
NA_REFUSAL = (
    "board-gate: `Board: N/A` needs a reason after the dash, and the reason's first word needs at least 3 characters "
    "(`Board: N/A - pixel-free, tooling only` passes; `Board: N/A - no pixel change` does not). "
    "Accepted forms: `Board: <board file>[, <board file>]` with a `Table: #8226 · <route> · <state>` line, "
    "or `Board: N/A - <reason>`. This refused the whole Bash call, not only the body: change the line, then run it again (#8412)."
)


def pr_verdict(root, cwd, command, tokens):
    files = changed_ui_files(cwd, base_of(tokens), head_of(tokens))
    if files is None or not files:
        return None  # no UI file touched → no check (the stated exemption), or not measurable
    try:
        body = body_of(command, tokens, cwd)
    except BodyFileMissing as missing:
        return (
            f"board-gate: body file {missing} not found — write it in an earlier call, "
            "not in the same Bash call as the command (the gate reads it before the call runs) (#2868)."
        )
    if body is None:
        return (
            "board-gate: this PR touches src/Web UI files and its body cannot be read from the "
            "command. Pass --body-file <file> (or --body) with a `Board:` line and a `Table:` line "
            "(#8412) — a generated body carries neither."
        )
    board = re.search(r"^\s*Board:\s*(.+)$", body, re.M)
    if not board:
        return (
            "board-gate: PR body has no `Board:` line. Name the board files "
            f"(`Board: Settings.html, DeskSettings.html`), or `Board: {NO_BOARD}`, or "
            "`Board: N/A - <reason>` for work that changes no pixel; the reason's first word needs at least 3 characters (#8412)."
        )
    value = board.group(1).strip()
    if re.match(r"^N/?A\b", value, re.I) and not re.search(r"[—–-]\s*\S{3,}", value):
        return NA_REFUSAL
    if re.match(r"^N/?A\b", value, re.I):
        return None
    names = global_boards(value)
    if names is not None:
        return global_verdict(root, names)
    table = re.findall(
        rf"^\s*Table:\s*#{TABLE_ISSUE}\s*·\s*(\S+)\s*·\s*(.+?)\s*$", body, re.M
    )
    claimed = {norm_route(r): s for r, s in table}
    touched = []
    for f in files:
        routes, _ = surface_of(root, f)
        touched += [r for r in routes if r not in touched]
    # flowos-ops#3132: a diff that touches a COMPONENT and no `@page` has no row of #8226 to name, so the Table line has
    # nothing to say; `Table: none - <component>` states that, and is refused when the diff does reach a route.
    if re.search(r"^\s*Table:\s*none\b", body, re.I | re.M):
        if touched:
            return (
                f"board-gate: `Table: none` says this PR changes no route, but its diff reaches {', '.join(touched)}. "
                f"Name each as `Table: #{TABLE_ISSUE} · <route> · <state>` (#8412)."
            )
        return None
    if not claimed:
        component_only = (
            ""
            if touched
            else " This diff reaches no route (a component only): write `Table: none - <component>` instead."
        )
        return (
            f"board-gate: PR body has no `Table: #{TABLE_ISSUE} · <route> · <state>` line. #{TABLE_ISSUE}'s "
            "table is where readiness is counted — update the row for each route this PR changes "
            f"(сверяется / совпадает / дефект P1|P2 #N / нет доски), then name it (#8412).{component_only}"
        )
    missing = [r for r in touched if r not in claimed]
    if missing:
        return f"board-gate: no `Table:` line for the routes this PR changes: {', '.join(missing)} (#8412)."
    try:
        live = fetch_table(cwd)
    except Exception as exc:
        return (
            f"board-gate: could not read #{TABLE_ISSUE} to cross-check the `Table:` lines ({exc}). "
            f"Unknown is not a pass; retry, or {OVERRIDE_ENV}=1 (logged)."
        )
    for route, state in claimed.items():
        if not STATE_RE.match(state):
            return f"board-gate: `Table:` state «{state}» for {route} is not one of сверяется / совпадает / дефект P# #N / {NO_BOARD} / — (row not checked yet)."
        if route not in live:
            return (
                f"board-gate: {route} has no row in #{TABLE_ISSUE} — add it before opening the PR: "
                f"node .claude/skills/verify/scripts/table-set.js --add '{route}' --after '<the list route>' "
                f"--boards='<board>' --state='<state>' [--note='…'] (a dry run; add --apply to write it, flowos-ops#3184)."
            )
        if live[route] != state:
            return (
                f"board-gate: PR body says {route} is «{state}», #{TABLE_ISSUE} says «{live[route]}». "
                f"Update the row (the table is the record), then the line."
            )
    return None


def pr_main(payload, root):
    command = (payload.get("tool_input") or {}).get("command")
    if not isinstance(command, str):
        return 0
    tokens = pr_command(command)
    if tokens is None:
        return 0
    if os.environ.get(OVERRIDE_ENV) == "1" or re.match(
        rf"^\s*{OVERRIDE_ENV}=1\s", command
    ):
        log_override(f"pr {command[:80]}")
        return 0
    cwd = str(payload.get("cwd") or root)
    message = pr_verdict(checkout_of(cwd, root), cwd, command, tokens)
    if message:
        sys.stderr.write(message + "\n")
        return 2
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
    if mode == "--record-read":
        record(payload, root)
        return 0
    if mode == "--pr-gate":
        return pr_main(payload, root)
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
