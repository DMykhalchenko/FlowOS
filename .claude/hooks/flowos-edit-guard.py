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
via `using Moq` / `Mock<` (not the bare word), so "Moq" in a string is fine.
"""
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

SKIP = """🚫 A skipped test needs a tracking issue (AGENTS.md — never leave a test [Skip]-ed without one).
Add the issue reference (#N) in the Skip reason, or remove the skip."""

# (predicate over (file_path_lower, content), message)
def _rules(fp, content):
    is_razor = fp.endswith(".razor")
    is_cs = fp.endswith(".cs")
    is_domain = "/domain/" in fp.replace("\\", "/")

    # Lowercase `style=` only — an HTML inline style attribute. A PascalCase Blazor
    # component param `Style="…"` is not an HTML inline style, so don't drop (?i) back in.
    if is_razor and re.search(r'\bstyle\s*=\s*"[^"]*:[^"]*"', content):
        return STYLE
    if is_cs:
        if re.search(r"(?m)^\s*using\s+Moq\b", content) or re.search(r"\bMock<", content):
            return MOQ
        # Any `throw new …Exception(` in domain except the sanctioned InvalidOperationException
        # (AGENTS.md wants a dot-namespaced InvalidOperationException for all domain errors).
        if is_domain and re.search(r"\bthrow\s+new\s+(?!InvalidOperationException\b)\w*Exception\s*\(", content):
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


def main():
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
