#!/usr/bin/env python3
"""PostToolUse(Edit|Write|NotebookEdit) hook — after editing a src/Web UI surface, surface
its docs/ui canon so the agent reads it and updates the canon SPEC-FIRST if the design
changes (#2258 — the docs/ui canon-check hard gate, AGENTS.md). Complements the pre-commit
canon-check (which catches drift at commit time) by surfacing the canon at edit time.

Non-blocking (PostToolUse; prints a pointer to stdout, never blocks), deduped per surface
per session (so it doesn't repeat on every edit to the same file), and fail-open.
"""
import json
import os
import sys


def main():
    try:
        payload = json.load(sys.stdin)
        ti = payload.get("tool_input") or {}
    except Exception:
        return 0

    fp = (ti.get("file_path") or ti.get("notebook_path") or "").replace("\\", "/")
    if "src/Web/" not in fp:
        return 0
    if not (fp.endswith(".razor") or fp.endswith(".razor.css")):
        return 0

    root = os.environ.get("CLAUDE_PROJECT_DIR", ".")
    stem = os.path.basename(fp).removesuffix(".css").removesuffix(".razor")
    if not stem:
        return 0

    # Dedupe per session + surface so the reminder lands once per surface, not per keystroke.
    session = str(payload.get("session_id") or "s")
    state = os.path.join(os.environ.get("TMPDIR", "/tmp"), f"flowos-canon-remind-{session}.seen")
    try:
        seen = set(open(state, encoding="utf-8").read().split("\n")) if os.path.exists(state) else set()
    except Exception:
        seen = set()
    if stem in seen:
        return 0
    try:
        with open(state, "a", encoding="utf-8") as fh:
            fh.write(stem + "\n")
    except Exception:
        pass

    if os.path.isdir(os.path.join(root, "docs/ui/components", stem)):
        canon = f"docs/ui/components/{stem}/ (spec.md + mockup.html + component-canon.md §)"
    else:
        canon = f"its page canon under docs/ui/pages/… (resolve with 'flowos canon {stem}'), or docs/ui/components/{stem}/ if it's a component"

    sys.stdout.write(
        f"📐 docs/ui canon-check ({stem}): read {canon} for this surface. "
        f"If the design changes, update the canon SPEC-FIRST (mockup + spec + §) — never a parallel mockup "
        f"(AGENTS.md hard gate). Resolve with 'flowos canon {stem}'.\n"
    )
    return 0


if __name__ == "__main__":
    sys.exit(main())
