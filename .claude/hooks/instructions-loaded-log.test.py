#!/usr/bin/env python3
"""Tests for the InstructionsLoaded logging hook.

Driven as SUBPROCESSES, per #2545: the fail-open guard lives in `if __name__ == "__main__"`, and a
suite that imports the module can never reach it — delete the guard and an import-based suite stays
green.

The load-bearing case is the NEGATIVE one. "The report says loaded" passes for every reason a name
can appear in a report, including a report that prints every rule it finds on disk regardless of
the log. What must be shown is that an unloaded rule is reported as NEVER LOADED — an instrument
that has not been shown to answer "no" is not evidence (AGENTS.md -> Evidence).
"""

import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path

HOOK = Path(__file__).with_name("instructions-loaded-log.py")

passed = 0
failed = 0


def ok(msg: str) -> None:
    global passed
    passed += 1
    print(f"  ok   {msg}")


def bad(msg: str) -> None:
    global failed
    failed += 1
    print(f"  FAIL {msg}")


def run(payload, tmp, project=None, report=False, raw=None):
    env = dict(os.environ)
    env["TMPDIR"] = str(tmp)
    if project:
        env["CLAUDE_PROJECT_DIR"] = str(project)
    args = [sys.executable, str(HOOK)] + (["--report"] if report else [])
    stdin = raw if raw is not None else json.dumps(payload)
    return subprocess.run(
        args,
        input=stdin,
        capture_output=True,
        text=True,
        env=env,
        cwd=str(project or Path.cwd()),
    )


def main() -> int:
    with tempfile.TemporaryDirectory() as td:
        tmp = Path(td) / "state"
        project = Path(td) / "proj"
        rules = project / ".claude" / "rules"
        rules.mkdir(parents=True)
        (rules / "loaded.md").write_text(
            '---\npaths:\n  - "src/**"\n---\n\nbody\n', encoding="utf-8"
        )
        (rules / "never.md").write_text(
            '---\npaths:\n  - "nowhere/**"\n---\n\nbody\n', encoding="utf-8"
        )
        (rules / "always.md").write_text(
            "no frontmatter, always on\n", encoding="utf-8"
        )

        r = run(
            {
                "session_id": "s1",
                "instruction_file_path": str(rules / "loaded.md"),
                "load_reason": "path_glob_match",
                "cwd": str(project),
            },
            tmp,
            project,
        )
        if r.returncode == 0 and r.stdout == "":
            ok("a load is recorded silently (the event returns nothing to the model)")
        else:
            bad(f"expected silent exit 0, got rc={r.returncode} stdout={r.stdout!r}")

        logs = list((tmp / "flowos-instructions-loaded").glob("*.jsonl"))
        if len(logs) == 1 and "loaded.md" in logs[0].read_text(encoding="utf-8"):
            ok("the load lands in a per-session jsonl")
        else:
            bad(f"expected one jsonl naming loaded.md, got {logs}")

        rep = run(None, tmp, project, report=True, raw="")
        if "loaded.md" in rep.stdout and "path_glob_match" in rep.stdout:
            ok("report names the rule that loaded, with its reason")
        else:
            bad(f"report did not name the loaded rule: {rep.stdout!r}")

        # THE load-bearing assertion.
        never_line = [ln for ln in rep.stdout.splitlines() if "never.md" in ln]
        if never_line and "NEVER LOADED" in never_line[0]:
            ok("report answers NO: a rule that never loaded is named as NEVER LOADED")
        else:
            bad(f"report failed to flag an unloaded rule: {never_line!r}")

        always_line = [ln for ln in rep.stdout.splitlines() if "always.md" in ln]
        if always_line and "always-on" in always_line[0]:
            ok(
                "a rule with no paths: frontmatter is classified always-on, not path-scoped"
            )
        else:
            bad(f"always-on classification wrong: {always_line!r}")

        # Fail-open paths. Each must exit 0: this hook measures, and a measurement that can break a
        # session is worse than no measurement.
        for label, kwargs in (
            ("malformed stdin", {"raw": "not json"}),
            ("empty stdin", {"raw": ""}),
            ("json that is not an object", {"raw": "[1,2]"}),
            (
                "payload with no instruction_file_path",
                {"raw": json.dumps({"session_id": "s2"})},
            ),
        ):
            rr = run(None, tmp, project, **kwargs)
            if rr.returncode == 0:
                ok(f"fail-open: {label} exits 0")
            else:
                bad(f"{label} exited {rr.returncode}: {rr.stderr!r}")

        empty_tmp = Path(td) / "empty"
        rr = run(None, empty_tmp, project, report=True, raw="")
        if "has not fired" in rr.stdout:
            ok(
                "an empty log reports a finding about the HOOK, not a clean bill of health"
            )
        else:
            bad(f"empty-log report was not explicit: {rr.stdout!r}")

    print(f"\n{passed} passed, {failed} failed")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
