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
repository ships verbatim on the open-core release (AGENTS.md → Internal identifiers, #4178).
Refer to it by env-var NAME ($FLOWOS_STAGING_HOST / $FLOWOS_TEAM_CHAT_ID / $FLOWOS_OWNER_CHAT_ID)
and keep the value in ~/.flowos/local.env, which a --channels session reads at runtime.
A private/loopback address (10./172.16-31./192.168./127.) is fine and does not trip this."""

SKIP = """🚫 A skipped test needs a tracking issue (AGENTS.md — never leave a test [Skip]-ed without one).
Add the issue reference (#N) in the Skip reason, or remove the skip."""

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


# (predicate over (file_path_lower, content), message)
def _rules(fp, content):
    is_razor = fp.endswith(".razor")
    is_cs = fp.endswith(".cs")
    is_domain = "/domain/" in fp.replace("\\", "/")
    is_binary_asset = fp.endswith(_BINARY_ASSET_EXT)

    # Shape-matched, never value-matched — this guard is itself a tracked file, so it must
    # recognise a leaked identifier without containing one. Two shapes cover every case #4178
    # found: a routable IPv4 literal, and a Telegram chat id passed to `reply`. Applies to
    # every tracked non-binary file, not only .md — a .py test fixture is exactly as much a
    # leak as a doc, and restricting to .md is what let one back into HEAD unnoticed (#4870).
    if not is_binary_asset and (
        _PUBLIC_IPV4.search(content) or _CHAT_ID.search(content)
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
        skip = re.search(r'\bSkip\s*=\s*"([^"]*)"', content)
        if skip and not re.search(r"#\d+", skip.group(1)):
            return SKIP
    return None


def check(file_path, content):
    """Return a guidance message if the added content violates a rule, else None."""
    if not file_path or not content:
        return None
    return _rules(file_path.lower(), content)


def scan(paths):
    """Repo-level mode: report any file whose CURRENT content trips a rule.

    The hook half only sees an Edit/Write, so a `sed`/heredoc rewrite — or any commit made
    outside a Claude Code session — reaches the tree unexamined. The pre-commit hook calls
    this over staged files so the same regexes gate both paths; two implementations in two
    languages would drift, and gitleaks' RE2 engine cannot express these lookarounds anyway.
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


def main():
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
        message = check(file_path, content)
    except Exception:
        return 0  # a bug in the guard's own regexes must never block a legit edit
    if message:
        sys.stderr.write(message.strip() + "\n")
        return 2
    return 0


if __name__ == "__main__":
    sys.exit(main())
