#!/usr/bin/env python3
"""PreToolUse(Edit|Write|NotebookEdit) hook — block AGENTS.md / CSP violations at
author-time, when they'd otherwise only surface in review or CI (#2252).

Inspects the edit's target file and the NEWLY-ADDED content (Edit.new_string /
Write.content / NotebookEdit.new_source) — never pre-existing code — and exits 2 with
guidance naming the correct approach. Single source of truth; the .sh wrapper forwards
stdin here and fails open if python3 is absent (a guard must never wedge legit work).

Escape hatch: add a `flowos-guard:allow` marker to the edit, or set FLOWOS_GUARD_OFF=1
in the session env, for a deliberate exception.

Rules are scoped so the DoD's false-positive cases can't trip them: the inline-style
rule only fires on .razor; the generic-throw rule only in a /Domain/ path; Moq is matched
via `using Moq` / `Mock<` (not the bare word), so "Moq" in a string is fine. The internal-
identifier rule is the one exception scoped WIDE on purpose — it applies to every tracked
non-binary file, because the leak it guards against is not language-specific (#4870).
"""

import io
import json
import os
import re
import subprocess
import sys

STYLE = """🚫 Inline style="…" is forbidden in .razor (CSP #602 — the strict Content-Security-Policy
blocks inline styles). Move the rule into the component's scoped `<Name>.razor.css` class and
reference it via `class="…"`."""

MOQ = """🚫 Moq is banned (AGENTS.md → Testing). Use NSubstitute for the rare double that's genuinely
needed (`Substitute.For<T>()`), and prefer testing domain logic through real aggregates."""

THROW = """🚫 Domain errors must be signalled via InvalidOperationException with a dot-namespaced message
key (AGENTS.md), e.g. `throw new InvalidOperationException("booking.class_is_full")` — never a generic
Exception/ArgumentException from domain logic."""

IDENT = """🚫 An internal operational identifier must not be written into a tracked file — this
repository ships verbatim on the open-core release (AGENTS.md → Internal identifiers, #4178/#6466).
Refer to it by its config-key NAME, never the value: $FLOWOS_STAGING_HOST for the staging host, or
Slack__TeamId / Slack__TopicChannels__<topic> / Slack__GeneralChannel / Slack__People__<n>__UserId
for the team chat — `flowos msg send` resolves the channel from the daemon and `ssh flowos` resolves
its own host from your SSH config, so neither ever needs the literal value written down.
A private/loopback address (10./172.16-31./192.168./127.) is fine and does not trip this."""

SKIP = """🚫 A skipped test needs a tracking issue (AGENTS.md — never leave a test [Skip]-ed without one).
Add the issue reference (#N) in the Skip reason, or remove the skip."""
SKIP_CONST = """🚫 A skipped test needs its tracking issue WRITTEN in the Skip reason (flowos-ops#3060): `Skip = SomeConstant` hides whether a #N is there.
Put the reason as a literal with the issue reference (Skip = "flaky, #1234"), or remove the skip."""
IGNORE = """🚫 An [Ignore]d test needs a tracking issue, like a Skip (flowos-ops#3060): a test switched off with no issue is read by nothing.
Put the issue reference in the reason — [Ignore("blocked by #1234")] — or remove the attribute."""

# Any IPv4 that is not loopback / RFC1918 / link-local / TEST-NET documentation range.
# Two exclusions are calibrated, not guessed — measured across all 547 tracked .md, the ONLY
# false positives were four-part VERSION numbers (`Chrome/151.0.0.0`, `Framework 15.1.0.0`),
# so a match preceded by `/` and one ending `.0.0` are both dropped. A host address ending
# `.0.0` is a network address, never a host, so that costs no real coverage.
_PUBLIC_IPV4 = re.compile(
    r"(?<![/\w])"
    r"\b(?!127\.|10\.|192\.168\.|169\.254\.|0\.|255\.|192\.0\.2\.|198\.51\.100\.|203\.0\.113\.)"
    r"(?!172\.(?:1[6-9]|2\d|3[01])\.)"
    r"(?:\d{1,3}\.){3}\d{1,3}\b(?<!\.0\.0)"
)
# A literal chat id handed to the `reply` tool, rather than one resolved at runtime.
_CHAT_ID = re.compile(r'chat_id\s*=\s*"?-?\d{6,}')

# The team chat cut over from Telegram to Slack (ADR-0002, flowos-ops), and #6466 found the
# guard was never extended: a Slack team/channel/user id (T.../C.../U... + 9-10 alphanumeric)
# is exactly the shape AGENTS.md -> Internal identifiers now says must never be a literal, and
# nothing here recognised it. A bare uppercase-alnum run of that length is NOT safe to match on
# its own — swept across all tracked non-binary files, 215 matches, every one of them an
# ordinary all-caps ENGLISH WORD (CODEOWNERS, UNRESOLVED, CONFIGURED, ...) with no digit in it.
# Real Slack ids are drawn from a mixed alphanumeric alphabet and always carry at least one
# digit, so requiring one is what tells the two apart — zero of the 215 swept matches had one.
_SLACK_ID = re.compile(r"\b[TCU][A-Z0-9]{9,10}\b")


def _has_slack_id(content):
    return any(any(c.isdigit() for c in m) for m in _SLACK_ID.findall(content))


# A Slack bot/app token literal (xoxb-.../xapp-.../xoxp-...) — distinctive enough on its own
# that no digit-presence check is needed; the hyphenated prefix does not occur in prose.
_SLACK_TOKEN = re.compile(r"\bxox[bpa]-[A-Za-z0-9-]{6,}\b|\bxapp-[A-Za-z0-9-]{6,}\b")

# Extensions that can never carry a readable ops identifier and are excluded so the check
# doesn't waste cycles matching noise inside binary content.
_BINARY_ASSET_EXT = (
    ".png",
    ".jpg",
    ".jpeg",
    ".gif",
    ".ico",
    ".woff",
    ".woff2",
    ".ttf",
    ".eot",
    ".pdf",
    ".zip",
    ".dll",
    ".pdb",
    ".exe",
    ".so",
    ".dylib",
    ".webp",
    ".mp4",
)


_COMMENT_LINE = re.compile(r"^\s*(?://|/\*|\*)")
_SKIP_CONSTANT = re.compile(
    r"\[\s*\w*(?:Fact|Theory)\b[^\]\n]*\bSkip\s*=\s*[A-Za-z_][\w.]*\s*[,)\]]"
)
_IGNORE_ATTRIBUTE = re.compile(r"\[\s*Ignore\b(?:\s*\(([^)]*)\))?\s*\]")


# (predicate over (file_path_lower, content), message)
def _rules(fp, content):
    is_razor = fp.endswith(".razor")
    is_cs = fp.endswith(".cs")
    is_domain = "/domain/" in fp.replace("\\", "/")
    is_binary_asset = fp.endswith(_BINARY_ASSET_EXT)

    # Shape-matched, never value-matched — this guard is itself a tracked file, so it must
    # recognise a leaked identifier without containing one. Four shapes cover every case found
    # so far: a routable IPv4 literal, a Telegram chat id passed to `reply`, a Slack
    # team/channel/user id, and a Slack bot/app token (#6466 — the Slack shapes were added
    # after the chat cut over from Telegram, ADR-0002). Applies to every tracked non-binary
    # file, not only .md — a .py test fixture is exactly as much a leak as a doc, and
    # restricting to .md is what let one back into HEAD unnoticed (#4870).
    if not is_binary_asset and (
        _PUBLIC_IPV4.search(content)
        or _CHAT_ID.search(content)
        or _has_slack_id(content)
        or _SLACK_TOKEN.search(content)
    ):
        return IDENT

    # Lowercase `style=` only — an HTML inline style attribute. A PascalCase Blazor
    # component param `Style="…"` is not an HTML inline style, so don't drop (?i) back in.
    if is_razor and re.search(r'\bstyle\s*=\s*"[^"]*:[^"]*"', content):
        return STYLE
    if is_cs:
        if re.search(r"(?m)^\s*using\s+Moq\b", content) or re.search(
            r"\bMock<", content
        ):
            return MOQ
        # Any `throw new …Exception(` in domain except the sanctioned InvalidOperationException
        # (AGENTS.md wants a dot-namespaced InvalidOperationException for all domain errors).
        if is_domain and re.search(
            r"\bthrow\s+new\s+(?!InvalidOperationException\b)\w*Exception\s*\(", content
        ):
            return THROW
        # Scope the issue-ref check to the Skip value itself, so an unrelated #123 / hex
        # elsewhere in the edit can't satisfy it for a genuinely untracked skip.
        # flowos-ops#3060: also a verbatim / interpolated literal (`@"…"`, `$"…"`), which the plain-quote pattern read as no Skip at all, and a Skip whose
        # reason is a constant — an attribute only, because `Skip = x` is an ordinary assignment elsewhere. A comment line is not a skip.
        for line in content.splitlines():
            if _COMMENT_LINE.match(line):
                continue
            literal = re.search(r'\bSkip\s*=\s*[$@]*"([^"]*)"', line)
            if literal and not re.search(r"#\d+", literal.group(1)):
                return SKIP
            if not literal and _SKIP_CONSTANT.search(line):
                return SKIP_CONST
            ignore = _IGNORE_ATTRIBUTE.search(line)
            if ignore and not re.search(r"#\d+", ignore.group(1) or ""):
                return IGNORE
    return None


# ---------------------------------------------------------------------------------------------------------
# TIME-003 at the moment of editing (flowos-ops#2888). The wall-clock ratchet (a CI test, a pre-commit scan)
# refused a direct `DateTime(Offset).UtcNow/Now/Today` read only at the commit; here it is refused where it is
# written, with the fix named. The detector, the file mask (`scope` / `skip`) and the exempt files are the SAME
# `WallClockReadDetector.txt` the two other layers read — never a copy. Net reads, not absolute reads: an edit
# is refused only when it RAISES the file's count (the ratchet's own rule: a rewrite that keeps it passes).
# ---------------------------------------------------------------------------------------------------------
_DETECTOR_RELATIVE = (
    "tests/Architecture/FlowOS.Tests.Architecture/WallClockReadDetector.txt"
)
_detector_cache = {}


def _detector():
    """(pattern, scope, skips, exempt) from the shared detector file, or None when it cannot be read."""
    root = os.environ.get("CLAUDE_PROJECT_DIR") or os.getcwd()
    if root in _detector_cache:
        return _detector_cache[root]
    result = None
    try:
        values = {}
        with open(os.path.join(root, _DETECTOR_RELATIVE), encoding="utf-8") as fh:
            for line in fh:
                line = line.rstrip("\n")
                if line and not line.startswith("#") and ": " in line:
                    key, _, value = line.partition(": ")
                    values.setdefault(key, []).append(value)
        result = (
            re.compile(values["pattern"][0]),
            re.compile(values["scope"][0]),
            [re.compile(v) for v in values.get("skip", [])],
            set(values.get("exempt", [])),
        )
    except Exception:
        result = None
    _detector_cache[root] = result
    return result


def _clock_reads(text, pattern):
    return sum(
        len(list(pattern.finditer(line)))
        for line in text.split("\n")
        if not line.lstrip().startswith("//")
    )


TIME = """🚫 [TIME-003] this edit adds {n} direct wall-clock read(s) (`DateTime(Offset).UtcNow/Now/Today`) to {rel}.
A test that reads the real clock passes today and fails when the clock moves (a DST edge, a later date), and
production code that does it cannot be tested at a fixed instant. Inject `TimeProvider` (`FakeTimeProvider` in a
test), use `StudioTime` for studio-local time, or pass the instant in as a parameter; in a test, a fixed instant
from one anchor per class. The rule and examples: .claude/rules/time-and-clocks.md. A read that is deliberate:
add the marker `flowos-guard:allow` to the edit and edit the baseline by hand so the review sees it."""


def wall_clock(file_path, ti):
    """A message when the edit raises the wall-clock read count of a file inside the detector's mask."""
    if not file_path or "old_string" not in ti and "content" not in ti:
        return None
    det = _detector()
    if det is None:
        return None  # the detector file cannot be read: no claim, and a guard must never block on its own absence
    pattern, scope, skips, exempt = det
    root = os.environ.get("CLAUDE_PROJECT_DIR") or os.getcwd()
    rel = os.path.relpath(file_path, root).replace("\\", "/")
    if rel.startswith("..") or rel in exempt or not scope.search(rel):
        return None
    if any(skip.search(rel) for skip in skips):
        return None
    if "old_string" in ti:  # Edit: the whole file after the edit minus the file now
        old_s, new_s = ti.get("old_string") or "", ti.get("new_string") or ""
        try:
            with open(file_path, encoding="utf-8") as fh:
                text = fh.read()
        except OSError:
            text = None
        if text is not None and old_s and old_s in text:
            after = (
                text.replace(old_s, new_s)
                if ti.get("replace_all")
                else text.replace(old_s, new_s, 1)
            )
            net = _clock_reads(after, pattern) - _clock_reads(text, pattern)
        else:  # the file cannot be simulated: count the slices
            net = _clock_reads(new_s, pattern) - _clock_reads(old_s, pattern)
    else:  # Write: the new content minus the file it overwrites
        try:
            with open(file_path, encoding="utf-8") as fh:
                before = _clock_reads(fh.read(), pattern)
        except OSError:
            before = 0
        net = _clock_reads(ti.get("content") or "", pattern) - before
    return TIME.format(n=net, rel=rel) if net > 0 else None


# ---------------------------------------------------------------------------------------------------------
# Tech debt found along the way is either done in the task or filed (flowos-ops#2887). A `TODO` / `FIXME` /
# `HACK` / `Workaround:` comment that carries no issue reference is debt nobody tracks: the prose rule («a
# discovered problem gets its own issue», AGENTS.md → A task is finished by its PR) had no check at all.
# Only ADDED lines count — a pre-existing marker on a line the edit leaves alone is not this edit's debt.
# ---------------------------------------------------------------------------------------------------------
_DEBT_EXTENSIONS = (
    ".cs",
    ".razor",
    ".py",
    ".ps1",
    ".sh",
    ".js",
    ".ts",
    ".css",
    ".yml",
    ".yaml",
)
_DEBT_MARKER = re.compile(r"\b(?:TODO|FIXME|HACK)\b|\bWorkaround:")
_COMMENT_OPENER = re.compile(r"//|/\*|#|<!--|@\*|^\s*\*")
_SHORTCUT_MARKER = re.compile(r"\bshortcut:")
_SHORTCUT_TRIGGER = re.compile(r"\bshortcut:[^,]+,\s*\S")
_ISSUE_REFERENCE = re.compile(r"(?:[A-Za-z0-9._-]+/[A-Za-z0-9._-]+)?#\d+")
_DEBT_EXEMPT_PREFIXES = (
    ".claude/hooks/flowos-edit-guard",
)  # the guard's own text and tests name the markers

DEBT = """🚫 a `TODO` / `FIXME` / `HACK` / `Workaround:` comment without an issue reference — tech debt that nobody tracks
({rel}: `{line}`). Do it in THIS task, or file it first (`flowos issue create …`; `gh issue create --repo
DMykhalchenko/flowos-ops` for tooling) and put `#N` (or `owner/repo#N`) on the line; the PR body's
`## Found along the way` names each finding or says `none`. A marker that is genuinely not debt: add
`flowos-guard:allow` to the edit."""


SHORTCUT = """🚫 a `shortcut:` comment that names no upgrade condition ({rel}: `{line}`). The form is
`shortcut: <the limit>, <when to upgrade>` — a deliberate shortcut without the second half is a TODO nobody can
trigger. State the limit and the condition that makes it wrong, or do the full version now. A comment that is
not a shortcut marker: add `flowos-guard:allow` to the edit."""


def untracked_debt(file_path, ti):
    """A message when the edit ADDS a debt marker line that carries no issue reference."""
    if not file_path or "old_string" not in ti and "content" not in ti:
        return None
    if not file_path.lower().endswith(_DEBT_EXTENSIONS):
        return None
    root = os.environ.get("CLAUDE_PROJECT_DIR") or os.getcwd()
    rel = os.path.relpath(file_path, root).replace("\\", "/")
    if rel.startswith(_DEBT_EXEMPT_PREFIXES):
        return None
    if "old_string" in ti:
        added = (ti.get("new_string") or "").split("\n")
        before = {ln.strip() for ln in (ti.get("old_string") or "").split("\n")}
    else:
        added = (ti.get("content") or "").split("\n")
        try:
            with open(file_path, encoding="utf-8") as fh:
                before = {ln.strip() for ln in fh.read().split("\n")}
        except OSError:
            before = set()
    for line in added:
        shortcut = _SHORTCUT_MARKER.search(line)
        if (
            shortcut
            and line.strip() not in before
            and _COMMENT_OPENER.search(line[: shortcut.start()])
            and not _SHORTCUT_TRIGGER.search(line)
        ):
            return SHORTCUT.format(rel=rel, line=line.strip()[:100])
        marker = _DEBT_MARKER.search(line)
        if (
            line.strip() in before  # a moved or re-indented line is not new debt
            or not marker
            or not _COMMENT_OPENER.search(line[: marker.start()])  # a word in a string
            or _ISSUE_REFERENCE.search(line)
        ):
            continue
        return DEBT.format(rel=rel, line=line.strip()[:100])
    return None


def check(file_path, content):
    """Return a guidance message if the added content violates a rule, else None."""
    if not file_path or not content:
        return None
    return _rules(file_path.lower(), content)


def scan(paths):
    """Whole-file mode: report any file whose CURRENT WORKING-TREE content trips a rule.

    The hook half only sees an Edit/Write, so a `sed`/heredoc rewrite — or any commit made
    outside a Claude Code session — reaches the tree unexamined. The same regexes must gate
    both paths; two implementations in two languages would drift, and gitleaks' RE2 engine
    cannot express these lookarounds anyway.

    NOT what the pre-commit hook calls any more (flowos-ops#1678) — see scan_staged. Kept for
    an explicit audit of a file in full, where "what does this file contain" is the question
    actually being asked. Two reasons it is the wrong question for a commit gate:

    · It reads the WORKING TREE, not the index, so it judges content that is not being
      committed — a staged line since edited is scored in its newer, unstaged form.
    · It reports findings on lines the commit never touched, which makes the cost of editing
      a file proportional to everything it has ever contained. That permanently stranded
      docs/ui/sitemap.html (a tracked export whose minified JS bundle contained digit runs
      shaped like an address; deleted in #5067) with no way back except --no-verify, which
      the same hook forbids.
    """
    findings = []
    for path in paths:
        try:
            content = io.open(path, encoding="utf-8", errors="ignore").read()
        except OSError:
            continue
        for lineno, line in enumerate(content.splitlines(), 1):
            if "flowos-guard:allow" in line:
                continue
            message = check(path, line)
            if message is IDENT:
                findings.append((path, lineno, line.strip()[:120]))
    for path, lineno, line in findings:
        sys.stderr.write(f"{path}:{lineno}: {line}\n")
    if findings:
        sys.stderr.write("\n" + IDENT.strip() + "\n")
        return 2
    return 0


def _staged_added_lines():
    """Yield (path, lineno, text) for every line the staged diff ADDS.

    The index is the authority — `git diff --cached` — not the working tree, so what is
    judged is exactly what would be committed.

    -U0 so no context line is mistaken for an addition: a context line is unchanged content
    and reporting it is the whole defect this replaces. `--no-renames` keeps a pure rename
    from re-reporting every line of a file whose content nobody touched.
    """
    out = subprocess.run(
        [
            "git",
            "diff",
            "--cached",
            "--unified=0",
            "--no-color",
            "--no-renames",
            "--diff-filter=ACMR",
        ],
        capture_output=True,
        text=True,
        errors="ignore",
    )
    if out.returncode != 0:
        # Not a git repo, or git is unavailable. Say nothing rather than pass silently —
        # the caller decides, because "no findings" and "could not look" are different
        # claims and collapsing them is how a guard becomes decorative.
        raise RuntimeError(out.stderr.strip() or "git diff --cached failed")

    path = None
    lineno = 0
    for line in out.stdout.splitlines():
        if line.startswith("+++ "):
            target = line[4:]
            # /dev/null is a deletion; there is nothing added to judge.
            path = (
                None
                if target == "/dev/null"
                else target[2:]
                if target.startswith("b/")
                else target
            )
            continue
        if line.startswith("@@"):
            m = re.match(r"@@ -\d+(?:,\d+)? \+(\d+)(?:,(\d+))? @@", line)
            lineno = int(m.group(1)) if m else 0
            continue
        if path is None or not line.startswith("+"):
            continue
        yield path, lineno, line[1:]
        lineno += 1


def scan_staged():
    """Commit gate: report only findings the STAGED DIFF introduces (flowos-ops#1678).

    A finding outside the diff cannot have been introduced by the commit being made, so
    reporting it blocks work on content the author never touched — and the escape hatch is
    worse than the block, because marking someone else's minified bundle `flowos-guard:allow`
    silences the guard on lines nobody has read.

    This is the same input `gitleaks protect --staged` reads, which is precisely why gitleaks
    stayed quiet on the file that stranded this guard.
    """
    findings = []
    for path, lineno, text in _staged_added_lines():
        if "flowos-guard:allow" in text:
            continue
        if check(path, text) is IDENT:
            findings.append((path, lineno, text.strip()[:120]))

    for path, lineno, text in findings:
        sys.stderr.write(f"{path}:{lineno}: {text}\n")
    if findings:
        sys.stderr.write("\n" + IDENT.strip() + "\n")
        return 2
    return 0


# ---------------------------------------------------------------------------------------------------------
# Tests that vanish (flowos-ops#3060). A test deleted, moved out of `tests/` or renamed to a backup name turns a red suite green without
# fixing anything, and the Edit/Write rules above never see it: it is a Bash command. This reads the command with shlex, the way
# flowos-first-guard does, and refuses `rm`, `git rm`, `mv`, `git mv` and `find … -delete` that take a file under `tests/` away.
# Idea source: `protect-tests` of karanb192/claude-code-hooks (MIT), ported. Build output under tests/ (bin, obj, TestResults, …) is not a test.
# Heuristic, stated as one: a path built at run time (`$DIR`, a glob the shell expands) is not seen, and `if` in settings.json does not see through
# `env`/`timeout` wrappers (hooks.md).
# ---------------------------------------------------------------------------------------------------------
TEST_REMOVAL = """🚫 A test is being removed or moved away: {what} (flowos-ops#3060).
Deleting, renaming away or moving a test out of tests/ makes a red suite green without fixing it. If the test is genuinely obsolete (its subject
was removed), say so in the PR's `## Found along the way` and put `# flowos-guard:allow` in the command (or a leading FLOWOS_GUARD_OFF=1);
otherwise fix the test, or skip it with a tracking issue (#N) in the Skip reason."""

_BUILD_DIRS = {
    "bin",
    "obj",
    "TestResults",
    "node_modules",
    "__pycache__",
    "playwright-report",
    ".pytest_cache",
}
_BACKUP_SUFFIXES = (".bak", ".orig", ".old", ".disabled", ".skip", ".tmp", "~")
_WRAPPERS = {
    "sudo",
    "command",
    "nohup",
    "time",
    "exec",
    "nice",
    "ionice",
    "env",
    "timeout",
    "stdbuf",
    "setsid",
}
_HEREDOC = re.compile(r"<<-?\s*(['\"]?)(\w+)\1\n.*?\n\s*\2\b", re.S)


def _under_tests(path, root, cwd):
    if not path or path.startswith("$") or "`" in path:
        return False
    full = os.path.normpath(os.path.join(cwd, os.path.expanduser(path)))
    rel = os.path.relpath(full, root).replace(os.sep, "/")
    if rel.startswith("../") or rel == "..":
        return False
    parts = rel.split("/")
    return parts[0] == "tests" and not (set(parts) & _BUILD_DIRS)


def _words(segment):
    import shlex

    try:
        tokens = shlex.split(segment)
    except ValueError:
        tokens = segment.split()
    i = 0
    while i < len(tokens):
        t = tokens[i]
        if (
            re.match(r"^[A-Za-z_]\w*=", t)
            or t in _WRAPPERS
            or (i > 0 and tokens[i - 1] == "timeout" and re.match(r"^\d+[smhd]?$", t))
        ):
            i += 1
            continue
        break
    return tokens[i:]


def test_removals(command, root, cwd):
    """What the command removes from tests/: a list of short descriptions, empty when it takes no test away."""
    found = []
    for segment in re.split(r"&&|\|\||;|\n|\|", _HEREDOC.sub("<<heredoc", command)):
        words = _words(segment)
        if not words:
            continue
        verb = os.path.basename(words[0])
        rest = words[1:]
        if verb == "cd":
            # `cd tests/Unit && rm BarTests.cs`: the next segments run from there
            target = next((w for w in rest if not w.startswith("-")), "")
            if target and not target.startswith("$"):
                cwd = os.path.normpath(os.path.join(cwd, os.path.expanduser(target)))
            continue
        if verb == "git":
            skip_next = False
            sub, args = None, []
            for w in rest:
                if skip_next:
                    skip_next = False
                elif w in ("-C", "-c"):
                    skip_next = True
                elif sub is None and not w.startswith("-"):
                    sub = w
                elif sub is not None:
                    args.append(w)
            verb, rest = (f"git {sub}" if sub else "git"), args
        operands = []
        for w in rest:
            if w == "--" or w.startswith("-"):
                continue
            operands.append(w)
        if verb in ("rm", "git rm"):
            found += [f"{verb} {p}" for p in operands if _under_tests(p, root, cwd)]
        elif verb in ("mv", "git mv") and len(operands) >= 2:
            *sources, dest = operands
            for s in sources:
                if _under_tests(s, root, cwd) and (
                    not _under_tests(dest, root, cwd) or dest.endswith(_BACKUP_SUFFIXES)
                ):
                    found.append(f"{verb} {s} → {dest}")
        elif verb == "find" and ("-delete" in rest or "-exec" in rest):
            roots = [w for w in rest if not w.startswith("-")][:1]
            if any(_under_tests(p, root, cwd) for p in roots) and (
                "-delete" in rest or "rm" in rest
            ):
                found.append(f"find {roots[0]} … -delete/-exec rm")
    return found


def bash_gate():
    try:
        payload = json.load(sys.stdin)
    except Exception:
        return 0
    command = (
        (payload or {}).get("tool_input", {}).get("command")
        if isinstance(payload, dict)
        else None
    )
    if not isinstance(command, str):
        return 0
    if (
        os.environ.get("FLOWOS_GUARD_OFF") == "1"
        or "flowos-guard:allow" in command
        or re.match(r"^\s*(?:\w+=\S*\s+)*FLOWOS_GUARD_OFF=1\s", command)
    ):
        return 0
    root = os.environ.get("CLAUDE_PROJECT_DIR") or os.getcwd()
    cwd = str((payload or {}).get("cwd") or root)
    try:
        found = test_removals(command, root, cwd)
    except Exception:
        return 0  # a bug in the guard's own parsing must never block a legit command
    if found:
        sys.stderr.write(TEST_REMOVAL.format(what="; ".join(found[:3])).strip() + "\n")
        return 2
    return 0


def main():
    if len(sys.argv) > 1 and sys.argv[1] == "--bash-gate":
        return bash_gate()
    if len(sys.argv) > 1 and sys.argv[1] == "--scan-staged":
        try:
            return scan_staged()
        except RuntimeError as exc:
            # A gate that cannot measure must not report "clean" (AGENTS.md -> Evidence:
            # unknown is not a claim). Fail loudly instead.
            sys.stderr.write(
                f"internal-identifier scan could not read the staged diff: {exc}\n"
            )
            return 1
    if len(sys.argv) > 1 and sys.argv[1] == "--scan":
        return scan(sys.argv[2:])

    try:
        payload = json.load(sys.stdin)
        ti = payload.get("tool_input") or {}
    except Exception:
        return 0

    file_path = ti.get("file_path") or ti.get("notebook_path") or ""
    content = ti.get("new_string") or ti.get("content") or ti.get("new_source") or ""

    if os.environ.get("FLOWOS_GUARD_OFF") == "1" or "flowos-guard:allow" in content:
        return 0

    try:
        message = (
            check(file_path, content)
            or wall_clock(file_path, ti)
            or untracked_debt(file_path, ti)
        )
    except Exception:
        return 0  # a bug in the guard's own regexes must never block a legit edit
    if message:
        sys.stderr.write(message.strip() + "\n")
        return 2
    return 0


if __name__ == "__main__":
    sys.exit(main())
