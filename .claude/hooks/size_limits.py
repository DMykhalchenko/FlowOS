"""The ONE table of size limits for agent memory and the rules layer (flowos-ops#2882).

`docs/process/memory-hygiene.md` shows the same numbers to people; `size-guard.py`, `handoff.py` and
`core-guard.test.py` read them from here, and `size-guard.test.py` fails when the document and this file
disagree. Change a number in one place and in that document, never in a hook.

Classes, and why each has the limit it has (measured on origin/main, 2026-11-20):
  memory          `MEMORY.md`, per user, outside the repository, loaded WHOLE every session. The revision
                  ends at `target`, the hook warns at `warn`, the hand-off nudge calls the revision due at
                  `revision` (the owner's 150-line rule).
  core            `AGENTS.md`, imported by `CLAUDE.md` and read whole by every session. It was 101 KB until
                  2027-01-02 (FlowOS#14146); reasons and cases belong in `docs/process/agent-rules/`.
  living-always   `learned-gotchas.md`, `learned-patterns.md`, `flowos-cli.md`: no `paths:` scope, so in every context.
  living-scoped   every other `learned-*.md`: loaded only where its `paths:` match.
  reference       `hooks.md`, `config-audit.md`: path-scoped reference documents with one very long line per
                  hook (hooks.md: 187 lines, 72 KB). A line count says nothing about them — exempt from lines,
                  held by a byte ceiling.
"""

from pathlib import PurePosixPath

MEMORY = {"target": 100, "warn": 120, "revision": 150}
CORE = {"bytes": 50 * 1024}
LIVING_ALWAYS = {"lines": 80, "bytes": 8 * 1024}
LIVING_SCOPED = {"lines": 100, "bytes": 10 * 1024}
REFERENCE = {"bytes": 100 * 1024}

ALWAYS_LOADED = ("learned-gotchas.md", "learned-patterns.md", "flowos-cli.md")
REFERENCE_FILES = ("hooks.md", "config-audit.md")


def classify(path):
    """The limit class of `path`, or None when it is not one of the guarded files."""
    p = PurePosixPath(str(path).replace("\\", "/"))
    if p.name == "MEMORY.md" and "memory" in p.parts:
        return "memory"
    if p.name == "AGENTS.md":
        return "core"
    if (
        p.parent.name == "rules"
        and p.parent.parent.name == ".claude"
        and p.suffix == ".md"
    ):
        if p.name in REFERENCE_FILES:
            return "reference"
        if p.name in ALWAYS_LOADED:
            return "living-always"
        return "living-scoped"
    return None


def verdict(cls, lines, size):
    """A one-line complaint when the file is over its limit, else None."""
    if cls == "memory" and lines >= MEMORY["warn"]:
        return (
            f"{lines} lines — past the warning line of {MEMORY['warn']} "
            f"(revision due at {MEMORY['revision']}, a revision ends at {MEMORY['target']})"
        )
    if cls in ("living-always", "living-scoped"):
        limit = LIVING_ALWAYS if cls == "living-always" else LIVING_SCOPED
        if lines > limit["lines"] or size > limit["bytes"]:
            return f"{lines} lines / {size} bytes — over the {limit['lines']} lines / {limit['bytes'] // 1024} KB budget"
    if cls == "core" and size > CORE["bytes"]:
        return (
            f"{size} bytes — over the {CORE['bytes'] // 1024} KB budget of the file every session reads whole: "
            "keep the rule, move its reason to docs/process/agent-rules/"
        )
    if cls == "reference" and size > REFERENCE["bytes"]:
        return f"{size} bytes — over the {REFERENCE['bytes'] // 1024} KB ceiling for a reference rule"
    return None


def table_cells():
    """The numbers as the document prints them, for the consistency test."""
    return {
        "memory": f"target {MEMORY['target']} · warn {MEMORY['warn']} · revision {MEMORY['revision']} lines",
        "core": f"no line budget · {CORE['bytes'] // 1024} KB",
        "living-always": f"{LIVING_ALWAYS['lines']} lines · {LIVING_ALWAYS['bytes'] // 1024} KB",
        "living-scoped": f"{LIVING_SCOPED['lines']} lines · {LIVING_SCOPED['bytes'] // 1024} KB",
        "reference": f"no line budget · {REFERENCE['bytes'] // 1024} KB",
    }
