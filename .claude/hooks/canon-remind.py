#!/usr/bin/env python3
"""PostToolUse(Edit|Write|NotebookEdit) hook — after editing a src/Web UI surface, surface
its docs/ui canon so the agent reads it and updates the canon SPEC-FIRST if the design
changes (#2258 — the docs/ui canon-check hard gate, AGENTS.md). Complements the pre-commit
canon-check (which catches drift at commit time) by surfacing the canon at edit time.

This is a reactive SAFETY NET, not the preventive gate: PostToolUse fires *after* the edit,
so it can't enforce read-canon-first — that stays the frontend-ux skill's job. It just makes
sure the right canon is in view. Non-blocking, deduped per surface per session, fail-open.

READ-BACK (flowos-ops#955). The #916 decision kept this hook on a raw fire count (1 firing /
2 sessions) — evidence it SPOKE, not that it REACHED anyone, which is the exact standard that
let it stay mute for months before #2545. It now names a concrete canon spec.md path per
firing (when one resolves) and records whether a later Read lands on it, using the same
mechanism `context-surface` proved out (flowos-ops#3028) — see hook_readback.py.
"""

import json
import os
import re
import sys

import hook_readback as rb

HOOK_NAME = "canon-remind"


BOARD_ROW = re.compile(
    r"^\|\s*(W[0-9A-Za-z]+-[0-9A-Za-z-]+)\s*\|\s*([A-Za-z0-9_]+)\s*\|"
)


def board_hint(root, stem):
    """D44-A4/T1 — name the design board for this surface and say where its ID goes.

    The screen map's rows are `| ID | Доска | form factor | title |`; a row whose «Доска» equals the
    file stem (or the stem without a `Page` suffix) is the board. Nothing found is not an error: the
    reminder then points at the map instead of naming a board it cannot prove.
    """
    base = "docs/ui/redesign"
    try:
        maps = sorted(
            n
            for n in os.listdir(os.path.join(root, base))
            if n.startswith("flowos-screen-map-")
        )
    except OSError:
        maps = []
    wanted = {stem, stem.removesuffix("Page")}
    for name in reversed(maps):
        try:
            with open(
                os.path.join(root, base, name), encoding="utf-8", errors="ignore"
            ) as fh:
                rows = [BOARD_ROW.match(line) for line in fh]
        except OSError:
            continue
        found = [(m.group(1), m.group(2)) for m in rows if m and m.group(2) in wanted]
        if found:
            ids = ", ".join(f"{i} ({b}.html)" for i, b in found)
            return (
                f" Board: {ids} in {base}/canvas/ — compare with a cdpshot.js screenshot at the "
                f"board's size, and put the ID in `Trace IDs:` of the issue and the PR (D44-T1)."
            )
        return (
            f" No board named {stem} in {base}/{name}: find it there and put its ID (W..-..) in "
            f"`Trace IDs:` of the issue and the PR (D44-T1)."
        )
    return ""


def resolve_canon(root, fp):
    """Return (message, canon_path) for a src/Web UI surface, or (None, None) if not applicable.

    canon_path is the concrete docs/ui spec.md this firing names, when one is resolvable — the
    path record_read compares a later Read against. It is None when the surface resolves to no
    single file (route unresolved, or the surface is a best-effort pointer only): such a firing
    is still real and still counted, just not folded into the read-rate ratio (see hook_readback).

    Component (docs/ui/components/<Name>/ exists) → the concrete component canon path.
    Page → resolve the canon by the file's own `@page "/route"` directive (a class name like
    CalendarPage can't map to a route, so grep the route instead). Else a best-effort pointer.
    """
    fp = fp.replace("\\", "/")
    if "src/Web/" not in fp or not (fp.endswith(".razor") or fp.endswith(".razor.css")):
        return None, None
    stem = os.path.basename(fp).removesuffix(".css").removesuffix(".razor")
    if not stem:
        return None, None

    if os.path.isdir(os.path.join(root, "docs/ui/components", stem)):
        canon_path = f"docs/ui/components/{stem}/spec.md"
        if not os.path.isfile(os.path.join(root, canon_path)):
            canon_path = None  # the component dir exists, but not (yet) its spec.md
        canon = (
            f"docs/ui/components/{stem}/ (spec.md + mockup.html + component-canon.md §)"
        )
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
            canon_path = f"docs/ui/pages{route}/spec.md"
            if not os.path.isfile(os.path.join(root, canon_path)):
                canon_path = (
                    None  # route resolved, but no spec.md sits at the expected path
                )
            canon = f"its page canon at docs/ui/pages/… for route {route}"
            resolve = f"flowos canon {route}"
        else:
            canon_path = None
            canon = f"docs/ui/components/{stem}/ (if a component) or its page canon via the file's @page route"
            resolve = f"flowos canon {stem}  # or the @page route"

    message = (
        f"📐 docs/ui canon-check ({stem}): read {canon} for this surface. "
        f"If the design changes, update the canon SPEC-FIRST (mockup + spec + §) — never a parallel mockup "
        f"(AGENTS.md hard gate). Resolve with '{resolve}'."
        f"{board_hint(root, stem)}"
    )
    return message, canon_path


def main(argv=None):
    argv = argv if argv is not None else sys.argv

    # PostToolUse(Read) mode: mark a previously-surfaced canon path as opened. Prints nothing —
    # a PostToolUse hook's stdout never reaches the agent anyway (#2545); this is a measurement
    # sink, read back later via --report.
    if len(argv) > 1 and argv[1] == "--record-read":
        try:
            payload = json.load(sys.stdin)
        except Exception:
            return 0
        root = os.environ.get("CLAUDE_PROJECT_DIR", ".")
        session_id = str(payload.get("session_id") or "")
        # Every path this call opened — a Read's `file_path`, or a Bash reading command's
        # operands. Not `file_path` alone: that counted only the Read tool (FlowOS#4716).
        read_paths = rb.read_paths_from_payload(payload, root)
        path = rb.state_path(HOOK_NAME, session_id)
        state = rb.load_state(path)
        if any(rb.record_read(state, rp, root) for rp in read_paths):
            rb.save_state(path, state)
        return 0

    if len(argv) > 1 and argv[1] == "--report":
        if len(argv) > 2:
            state, scope = (
                rb.load_state(rb.state_path(HOOK_NAME, argv[2])),
                f"session {argv[2]}",
            )
        else:
            states = rb.all_session_states(HOOK_NAME)
            state, scope = (
                rb.merge_states(states),
                f"all {len(states)} recorded session(s)",
            )
        sys.stdout.write(rb.format_report(state, scope, "canon-remind") + "\n")
        return 0

    try:
        payload = json.load(sys.stdin)
        ti = payload.get("tool_input") or {}
    except Exception:
        return 0

    fp = ti.get("file_path") or ti.get("notebook_path") or ""
    root = os.environ.get("CLAUDE_PROJECT_DIR", ".")
    message, canon_path = resolve_canon(root, fp)
    if not message:
        return 0

    stem = (
        os.path.basename(fp.replace("\\", "/"))
        .removesuffix(".css")
        .removesuffix(".razor")
    )

    # Dedupe per session + surface so the reminder lands once per surface, not per keystroke.
    session = str(payload.get("session_id") or "s")
    seen_file = os.path.join(
        os.environ.get("TMPDIR", "/tmp"), f"flowos-canon-remind-{session}.seen"
    )
    try:
        seen = (
            set(open(seen_file, encoding="utf-8").read().split("\n"))
            if os.path.exists(seen_file)
            else set()
        )
    except Exception:
        seen = set()
    if stem in seen:
        return 0
    try:
        with open(seen_file, "a", encoding="utf-8") as fh:
            fh.write(stem + "\n")
    except Exception:
        pass

    rb_path = rb.state_path(HOOK_NAME, session)
    rb_state = rb.load_state(rb_path)
    if canon_path:
        rb.record_surfaced(rb_state, canon_path)
    else:
        rb.record_untracked(
            rb_state, "no concrete spec.md resolved (route/component unresolved)"
        )
    rb.save_state(rb_path, rb_state)

    # A PostToolUse hook's plain stdout does NOT reach the agent — it is shown to the user and
    # dropped (proved live, #2545: the hook printed correctly by hand and the agent received
    # nothing on the matching edit). The reminder only lands as JSON additionalContext.
    json.dump(
        {
            "hookSpecificOutput": {
                "hookEventName": "PostToolUse",
                "additionalContext": message,
            }
        },
        sys.stdout,
    )
    sys.stdout.write("\n")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except SystemExit:
        raise
    except BaseException:
        # A reminder hook must never fail a tool result — not a corrupt state file, not an
        # unreadable payload, nothing (same fail-open contract as context-surface.py).
        sys.exit(0)
