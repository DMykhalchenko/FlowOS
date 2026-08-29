#!/usr/bin/env python3
"""InstructionsLoaded hook — record which instruction file loaded, when, and why.

FlowOS#4705 split the always-on instruction set into path-scoped `.claude/rules/`. A split is only
worth doing if the scoped rule actually reaches the model, and that is not observable from the
split having happened: a rule with a `paths:` list loads when Claude READS a matching file, so a
typo in a glob, a renamed directory, or a rule nothing ever matches all look identical from here —
the file simply stays quiet, exactly as a correctly-scoped rule does on an unrelated task.

So this hook is the instrument that can answer "no". It appends one JSON line per load and prints
nothing; `--report` turns the log into the two numbers that decide whether the split worked:
which rules load unconditionally, and which path-scoped rules have never once matched.

The event cannot return output to the model (documented), so there is nothing to suppress and no
dedupe to run — logging is the whole job. Fail-open: a measurement must never cost a session.
"""

import json
import os
import sys
from datetime import datetime, timezone
from pathlib import Path


def log_dir() -> Path:
    base = os.environ.get("TMPDIR", "/tmp")
    return Path(base) / "flowos-instructions-loaded"


def record(payload: dict) -> None:
    session = payload.get("session_id") or "unknown"
    path = payload.get("instruction_file_path") or ""
    if not path:
        return
    d = log_dir()
    d.mkdir(parents=True, exist_ok=True)
    row = {
        "at": datetime.now(timezone.utc).isoformat(timespec="seconds"),
        "session": session,
        # Relative to cwd when possible: an absolute path is noise in a report, and on a worktree
        # run the same rule file has a different absolute path every time.
        "file": os.path.relpath(path, payload.get("cwd") or os.getcwd())
        if os.path.isabs(path)
        else path,
        "reason": payload.get("load_reason") or "unknown",
    }
    with (d / f"{session}.jsonl").open("a", encoding="utf-8") as fh:
        fh.write(json.dumps(row, ensure_ascii=False) + "\n")


def declared_rules(root: Path) -> dict:
    """Every rule file on disk and whether it declares a `paths:` scope.

    Read from the filesystem, not from the log, because the whole question is which rules NEVER
    appear in the log. A report built only from what loaded cannot name what did not.
    """
    out = {}
    rules = root / ".claude" / "rules"
    if not rules.is_dir():
        return out
    for f in sorted(rules.rglob("*.md")):
        head = ""
        try:
            head = f.read_text(encoding="utf-8", errors="replace")[:2000]
        except OSError:
            pass
        scoped = head.startswith("---") and "paths:" in head.split("---", 2)[1]
        out[os.path.relpath(f, root)] = scoped
    return out


def report(session: str | None) -> int:
    d = log_dir()
    files = sorted(d.glob("*.jsonl")) if d.is_dir() else []
    if session:
        files = [f for f in files if f.stem == session]
    rows = []
    for f in files:
        for line in f.read_text(encoding="utf-8", errors="replace").splitlines():
            try:
                rows.append(json.loads(line))
            except json.JSONDecodeError:
                continue

    if not files:
        print(
            "instructions-loaded: no log yet — the hook has not fired in any session."
        )
        print(
            "That is a finding about the HOOK, not about the rules. Check it is wired in"
        )
        print(
            ".claude/settings.json under an InstructionsLoaded block, and that this build"
        )
        print("supports the event (2.1.211+ for path-scoped rules).")
        return 0

    counts: dict[tuple, int] = {}
    for r in rows:
        counts[(r.get("file", "?"), r.get("reason", "?"))] = (
            counts.get((r.get("file", "?"), r.get("reason", "?")), 0) + 1
        )

    print(f"instructions-loaded — {len(rows)} loads over {len(files)} session(s)\n")
    print(f"  {'loads':>6}  {'reason':<16} file")
    for (fname, reason), n in sorted(counts.items(), key=lambda kv: -kv[1]):
        print(f"  {n:>6}  {reason:<16} {fname}")

    root = Path(os.environ.get("CLAUDE_PROJECT_DIR") or os.getcwd())
    declared = declared_rules(root)
    if declared:
        seen = {r.get("file") for r in rows}
        print("\n  rule files on disk:")
        for fname, scoped in declared.items():
            hit = any(
                s and os.path.basename(s) == os.path.basename(fname) for s in seen
            )
            kind = "path-scoped" if scoped else "always-on"
            mark = "loaded" if hit else "NEVER LOADED"
            print(f"    {mark:<12} {kind:<12} {fname}")
        print(
            "\n  A path-scoped rule that never loaded is not yet a defect — it means no file it\n"
            "  scopes to has been read in these sessions. It IS a defect if the task did touch\n"
            "  those files. An always-on rule that never loaded is a defect either way."
        )
    return 0


def main() -> int:
    if "--report" in sys.argv:
        args = [a for a in sys.argv[1:] if a != "--report"]
        return report(args[0] if args else None)
    try:
        payload = json.load(sys.stdin)
    except (json.JSONDecodeError, ValueError):
        return 0
    if not isinstance(payload, dict):
        return 0
    record(payload)
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception:
        # Fail-open, deliberately broad: this hook measures, and a measurement that can break a
        # session is worse than no measurement.
        sys.exit(0)
