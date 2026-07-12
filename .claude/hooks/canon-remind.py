#!/usr/bin/env python3
"""PostToolUse(Edit|Write|NotebookEdit) hook — after editing a src/Web UI surface, surface
its docs/ui canon so the agent reads it and updates the canon SPEC-FIRST if the design
changes (#2258 — the docs/ui canon-check hard gate, AGENTS.md). Complements the pre-commit
canon-check (which catches drift at commit time) by surfacing the canon at edit time.

This is a reactive SAFETY NET, not the preventive gate: PostToolUse fires *after* the edit,
so it can't enforce read-canon-first — that stays the frontend-ux skill's job. It just makes
sure the right canon is in view. Non-blocking, deduped per surface per session, fail-open.
"""
import json
import os
import re
import sys


def resolve_canon(root, fp):
    """Return the canon reminder for a src/Web UI surface, or None if not applicable.

    Component (docs/ui/components/<Name>/ exists) → the concrete component canon path.
    Page → resolve the canon by the file's own `@page "/route"` directive (a class name like
    CalendarPage can't map to a route, so grep the route instead). Else a best-effort pointer.
    """
    fp = fp.replace("\\", "/")
    if "src/Web/" not in fp or not (fp.endswith(".razor") or fp.endswith(".razor.css")):
        return None
    stem = os.path.basename(fp).removesuffix(".css").removesuffix(".razor")
    if not stem:
        return None

    if os.path.isdir(os.path.join(root, "docs/ui/components", stem)):
        canon = f"docs/ui/components/{stem}/ (spec.md + mockup.html + component-canon.md §)"
        resolve = f"flowos canon {stem}"
    else:
        route = None
        try:
            with open(os.path.join(root, fp), encoding="utf-8", errors="ignore") as fh:
                m = re.search(r'@page\s+"([^"]+)"', fh.read())
                if m:
                    route = m.group(1)
        except Exception:
            pass
        if route:
            canon = f"its page canon at docs/ui/pages/… for route {route}"
            resolve = f"flowos canon {route}"
        else:
            canon = f"docs/ui/components/{stem}/ (if a component) or its page canon via the file's @page route"
            resolve = f"flowos canon {stem}  # or the @page route"

    return (
        f"📐 docs/ui canon-check ({stem}): read {canon} for this surface. "
        f"If the design changes, update the canon SPEC-FIRST (mockup + spec + §) — never a parallel mockup "
        f"(AGENTS.md hard gate). Resolve with '{resolve}'."
    )


def main():
    try:
        payload = json.load(sys.stdin)
        ti = payload.get("tool_input") or {}
    except Exception:
        return 0

    fp = ti.get("file_path") or ti.get("notebook_path") or ""
    root = os.environ.get("CLAUDE_PROJECT_DIR", ".")
    message = resolve_canon(root, fp)
    if not message:
        return 0

    stem = os.path.basename(fp.replace("\\", "/")).removesuffix(".css").removesuffix(".razor")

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

    # A PostToolUse hook's plain stdout does NOT reach the agent — it is shown to the user and
    # dropped (proved live, #2545: the hook printed correctly by hand and the agent received
    # nothing on the matching edit). The reminder only lands as JSON additionalContext.
    json.dump(
        {"hookSpecificOutput": {"hookEventName": "PostToolUse", "additionalContext": message}},
        sys.stdout,
    )
    sys.stdout.write("\n")
    return 0


if __name__ == "__main__":
    sys.exit(main())
