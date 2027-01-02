#!/usr/bin/env python3
"""Tests for size-guard.py and size_limits.py — driven as subprocesses (#2545)."""

import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).parent
sys.path.insert(0, str(HERE))
import size_limits as L  # noqa: E402

HOOK = HERE / "size-guard.py"
DOC = HERE.parents[1] / "docs" / "process" / "memory-hygiene.md"


def run():
    failures = []

    def check(name, cond):
        print(f"  {'✓' if cond else '✗'} {name}")
        if not cond:
            failures.append(name)

    # --- classification
    check(
        "MEMORY.md under a memory directory is `memory`",
        L.classify("/h/.claude/projects/x/memory/MEMORY.md") == "memory",
    )
    check(
        "a MEMORY.md elsewhere is not guarded", L.classify("/r/docs/MEMORY.md") is None
    )
    check(
        "learned-gotchas.md is living-always",
        L.classify("/r/.claude/rules/learned-gotchas.md") == "living-always",
    )
    check(
        "learned-patterns.md is living-always",
        L.classify("/r/.claude/rules/learned-patterns.md") == "living-always",
    )
    check(
        "flowos-cli.md (the known gaps) is living-always: in every context",
        L.classify("/r/.claude/rules/flowos-cli.md") == "living-always",
    )
    check(
        "another learned-*.md is living-scoped",
        L.classify("/r/.claude/rules/learned-web-ui-traps.md") == "living-scoped",
    )
    check(
        "hooks.md and config-audit.md are reference",
        L.classify("/r/.claude/rules/hooks.md") == "reference"
        and L.classify("/r/.claude/rules/config-audit.md") == "reference",
    )
    check(
        "AGENTS.md is core, and held by bytes alone",
        L.classify("/r/AGENTS.md") == "core"
        and L.classify("/r/docs/MY-AGENTS.md") is None
        and L.verdict("core", 5000, L.CORE["bytes"]) is None
        and L.verdict("core", 10, L.CORE["bytes"] + 1) is not None,
    )
    check(
        "the AGENTS.md of this repository is inside its budget",
        len((HERE.parents[1] / "AGENTS.md").read_bytes()) <= L.CORE["bytes"],
    )
    check(
        "a file outside .claude/rules is not guarded",
        L.classify("/r/docs/process/x.md") is None
        and L.classify("/r/src/a.cs") is None,
    )

    # --- verdict boundaries
    check(
        "memory: 119 lines silent, 120 warns",
        L.verdict("memory", 119, 0) is None and L.verdict("memory", 120, 0) is not None,
    )
    la = L.LIVING_ALWAYS
    check(
        "living-always: at the limit silent, one line over warns",
        L.verdict("living-always", la["lines"], la["bytes"]) is None
        and L.verdict("living-always", la["lines"] + 1, 10) is not None,
    )
    check(
        "living-always: bytes over warns even with few lines",
        L.verdict("living-always", 5, la["bytes"] + 1) is not None,
    )
    ls = L.LIVING_SCOPED
    check(
        "living-scoped has its own, larger budget",
        L.verdict("living-scoped", la["lines"] + 5, 100) is None
        and L.verdict("living-scoped", ls["lines"] + 1, 100) is not None,
    )
    check(
        "reference: exempt from lines, held by bytes",
        L.verdict("reference", 5000, 1000) is None
        and L.verdict("reference", 10, L.REFERENCE["bytes"] + 1) is not None,
    )

    # --- the document and the module say the same
    doc = DOC.read_text(encoding="utf-8")
    for cls, cell in L.table_cells().items():
        check(
            f"memory-hygiene.md prints the {cls} limit as size_limits.py has it",
            cell in doc,
        )

    # --- the hook
    with tempfile.TemporaryDirectory() as tmp:
        mem = Path(tmp, "memory")
        mem.mkdir()
        rules = Path(tmp, ".claude", "rules")
        rules.mkdir(parents=True)

        def call(path, session="s1"):
            return subprocess.run(
                [sys.executable, str(HOOK)],
                input=json.dumps(
                    {"session_id": session, "tool_input": {"file_path": str(path)}}
                ),
                capture_output=True,
                text=True,
                env={**os.environ, "TMPDIR": tmp},
            )

        def context(r):
            return (
                json.loads(r.stdout)["hookSpecificOutput"]["additionalContext"]
                if r.stdout
                else ""
            )

        big = mem / "MEMORY.md"
        big.write_text("\n".join(f"- {i}" for i in range(125)), encoding="utf-8")
        r = call(big)
        check(
            "an over-limit MEMORY.md gets one warning through additionalContext",
            "125 lines" in context(r)
            and "compress and deduplicate" in context(r)
            and r.returncode == 0,
        )
        check("…once per file per session", call(big).stdout == "")
        check("…again in another session", call(big, "s2").stdout != "")
        big.write_text("- a\n- b\n", encoding="utf-8")
        check("a file below its limit is silent", call(big, "s3").stdout == "")
        living = rules / "learned-gotchas.md"
        living.write_text("x\n" * (L.LIVING_ALWAYS["lines"] + 1), encoding="utf-8")
        check(
            "an over-limit living file warns and names the budget",
            "budget" in context(call(living)),
        )
        other = Path(tmp, "notes.md")
        other.write_text("x\n" * 500, encoding="utf-8")
        check("a file outside the guarded set is silent", call(other).stdout == "")
        check(
            "an unreadable path is silent, not a crash",
            call(Path(tmp, "nope", "MEMORY.md")).returncode == 0,
        )
        check(
            "unparseable payload → fail-open",
            subprocess.run(
                [sys.executable, str(HOOK)],
                input="nope",
                capture_output=True,
                text=True,
            ).returncode
            == 0,
        )
        rep = subprocess.run(
            [sys.executable, str(HOOK), "--report"],
            capture_output=True,
            text=True,
            env={**os.environ, "TMPDIR": tmp},
        ).stdout
        check(
            "the report counts the warnings by class",
            "warnings raised: 3" in rep and "memory" in rep,
        )

    # --- a missing limits module takes no hook down (review of #11027)
    import shutil

    with tempfile.TemporaryDirectory() as tmp:
        lone = Path(tmp, "hooks")
        lone.mkdir()
        for name in ("size-guard.py", "garden-due.py", "handoff.py"):
            shutil.copy(HERE / name, lone / name)
        mem = Path(tmp, "memory")
        mem.mkdir()
        mem.joinpath("MEMORY.md").write_text("- a\n" * 160, encoding="utf-8")
        env = {
            **os.environ,
            "TMPDIR": tmp,
            "CLAUDE_PROJECT_DIR": tmp,
            "FLOWOS_MEMORY_DIR": str(mem),
        }
        guard = subprocess.run(
            [sys.executable, str(lone / "size-guard.py")],
            input=json.dumps(
                {"session_id": "x", "tool_input": {"file_path": str(mem / "MEMORY.md")}}
            ),
            capture_output=True,
            text=True,
            env=env,
        )
        check(
            "size-guard without size_limits.py exits 0 and says nothing",
            guard.returncode == 0 and guard.stdout == "",
        )
        due = subprocess.run(
            [sys.executable, str(lone / "garden-due.py")],
            input="{}",
            capture_output=True,
            text=True,
            env={**env, "FLOWOS_GH_BIN": str(Path(tmp, "nope"))},
        )
        check(
            "garden-due without size_limits.py exits 0 (the size trigger is silent)",
            due.returncode == 0,
        )
        os.makedirs(Path(tmp, "flowos-context"), exist_ok=True)
        hand = subprocess.run(
            [sys.executable, str(lone / "handoff.py"), "--nudge"],
            input=json.dumps({"session_id": "x"}),
            capture_output=True,
            text=True,
            env=env,
        )
        check(
            "handoff without size_limits.py still nudges the revision at 150 lines (the fallback)",
            hand.returncode == 0
            and "160 lines" in hand.stdout
            and "150" in hand.stdout,
        )

    print(f"{'FAILED' if failures else 'OK'}: {len(failures)} failure(s)")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
