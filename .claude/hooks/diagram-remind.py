#!/usr/bin/env python3
"""PostToolUse(Edit|Write) hook — on the first touch of a module's DOMAIN this session, put that
module's class diagram in view and say what to look for in it.

Why this exists (#2536). The `Diagrams reviewed:` field on every issue and PR asks "did you read
it", and "N/A — no module boundary touched" is a truthful answer that costs nothing — so the gate
degraded into a ritual. Meanwhile the one question the diagram answers better than the code did go
unasked, twice in one session, on the same module:

  ScheduleSlot carried a Discipline; RecurringSchedule did not      → #2507
  ScheduleSlot carried a Hall;       RecurringSchedule did not      → #2530

Both were found by a COMPILER ERROR after the change was already designed. Both are visible in one
glance at Scheduling.mmd: two sibling aggregates, side by side, one missing a field the other has.
A class diagram is bad at telling you what a type does — you read the code faster. It is uniquely
good at showing you where the siblings DIVERGE, because the code shows you one file at a time.

So this hook does not ask you to "review the diagram". It names the specific thing to look for, and
it is deliberately not a gate: it fires after the edit, is deduped per module per session, and never
blocks. Disable by removing the entry from .claude/settings.json.

THE SECOND HALF — behaviour, on the edit where the domain is NOT touched (#2545).

The structural half above fires only on `*.Domain/`. But the two worst defects of the /admin/* fold
epic were made with the domain untouched — while writing the Web surface that hangs an action on a
row:

  Order.Cancel() REFUSES a Pending order; the row offered «Скасувати» anyway    → #2520
  A read hid every draft from the app behind `.Where(x => x.InstructorId.HasValue)`

A class diagram cannot catch either, and this is not a gap in our diagrams — it is what a class
diagram IS. It shows that Order HAS a Cancel(); it cannot show that Cancel() throws for Pending. It
shows a query exists; it cannot show what the query filters out. Structure is drawable; behaviour is
not. So the hook says the behaviour half on precisely the edits where the mistake gets made — the
detail sheet, the Web client, the feed source — and it says the one thing that actually caught both:
RUN the action against a live database. Not a diagram, not a document, not 2280 green tests. And not
a screenshot: a screenshot shows a key that EXISTS, never a key that WORKS.

DELIVERY — proved live, not read in a doc (#2545). A PostToolUse hook's plain stdout does NOT reach
the agent: it is shown to the user and dropped. Proved by running canon-remind by hand (it printed
correctly, exit 0) and then making the matching edit (the agent received nothing). The reminder only
lands as JSON `hookSpecificOutput.additionalContext` — verified in the same session, same hook, same
file: stdout → silence, additionalContext → delivered. Both hooks had been talking to nobody: the
user saw a reminder the agent never got, which is worse than no hook, because everyone believed it
was there.

READ-BACK (flowos-ops#955). The #916 decision kept this hook on a raw fire count — 0 firings across
the session measured — which answers "did it speak", not "did it reach anyone". The structural half
names a concrete `.tmp/flowos/diagrams/modules/<Module>.mmd` path per firing (when the diagram has
actually been generated) and records whether a later Read lands on it. The behaviour half names NO
file at all — that is not a gap to close, it is what the half IS (see the module docstring above) —
so it is counted as a firing and reported honestly as one, never folded into a ratio it cannot
support. Same mechanism `context-surface` proved out (flowos-ops#3028) — see hook_readback.py.
"""

import json
import os
import re
import sys

import hook_readback as rb

HOOK_NAME = "diagram-remind"

MODULE_RE = re.compile(r"src/Modules/([^/]+)/[^/]*\.Domain/")

# The Web surfaces that hang an action on a row or shape what a row shows. These are the edits where
# a domain rule gets assumed instead of asked — and where the structural half above stays silent.
WEB_ACTION_RE = re.compile(
    r"src/Web/[^/]+/.*?("
    r"Detail\.razor"  # a detail sheet: the dock keys ARE the transitions you claim are legal
    r"|Client\.cs"  # a Web client: it calls the handlers, so it decides which are offered
    r"|FeedSource\.cs"  # a projection: its .Where() decides what the whole app can never see
    r")$"
)


def module_of(fp):
    """The module whose DOMAIN this file belongs to, or None."""
    fp = fp.replace("\\", "/")
    if not fp.endswith(".cs"):
        return None
    m = MODULE_RE.search(fp)
    return m.group(1) if m else None


def web_surface_of(fp):
    """The Web action-surface this file is, or None. Independent of module_of: the domain is NOT
    touched on these edits, which is exactly why the structural half never fires for them."""
    fp = fp.replace("\\", "/")
    m = WEB_ACTION_RE.search(fp)
    return os.path.basename(fp) if m else None


def behaviour_message_for(surface):
    return (
        f"⚖️ {surface} — you are about to let the UI assert a domain rule. ASK THE DOMAIN, don't copy "
        f"the old screen.\n"
        f"   A class diagram is silent here, and that is what a class diagram IS: it shows that Order "
        f"HAS a Cancel(); it cannot show that Cancel() REFUSES a Pending order. It shows a query "
        f"exists; it cannot show what the query filters away.\n"
        f"   Before you offer an action on a row: read the aggregate's own guards (`throw new "
        f'InvalidOperationException("…")`) and see which states REFUSE it. Before you trust a read: '
        f"read its `.Where(...)` and see what it hides from the entire app.\n"
        f"   Both scars are real: the row offered «Скасувати» on a Pending order that the domain "
        f"refuses (#2520 — I had copied the retired screen's rule), and `.Where(x => "
        f"x.InstructorId.HasValue)` hid every draft from the whole application, visible nowhere but "
        f"inside that one query body.\n"
        f"   And what finally caught both: RUNNING the action against a live database. Not a diagram, "
        f"not a spec, not a green suite. **A screenshot does not count — it shows a key that EXISTS, "
        f"never a key that WORKS.** (/verify)"
    )


def diagram_path_if_exists(root, module):
    """The concrete diagram path this module's reminder would name, or None when the diagram
    has not been generated — a `flowos diagram generate` instruction names no file to track."""
    rel = f".tmp/flowos/diagrams/modules/{module}.mmd"
    return rel if os.path.exists(os.path.join(root, rel)) else None


def message_for(root, module):
    rel = f".tmp/flowos/diagrams/modules/{module}.mmd"
    exists = os.path.exists(os.path.join(root, rel))
    where = (
        f"read {rel}" if exists else f"generate it: `flowos diagram generate {module}`"
    )

    return (
        f"📐 {module} domain touched — {where}\n"
        f"   Look for ONE thing: where the module's aggregates DIVERGE. The diagram draws them side by "
        f"side, which the code never does — you read one file at a time, so a field that a sibling "
        f"aggregate is missing is invisible until the compiler finds it.\n"
        f"   That is not hypothetical: RecurringSchedule was missing the Discipline (#2507) and then the "
        f"Hall (#2530) that ScheduleSlot carried. Same module, same shape, twice — both caught by a build "
        f"error, after the design was already fixed.\n"
        f"   A diagram whose sources have moved on is worse than none, because it is trusted: "
        f"`flowos diagram check {module}` (--fix to regenerate). And when the PR asks "
        f"'Diagrams reviewed:', answer what it SHOWED about the neighbouring aggregates — 'N/A' is what "
        f"a ritual looks like."
    )


def emit(message):
    """A PostToolUse hook's plain stdout does NOT reach the agent — the user sees it and it is
    dropped (proved live, #2545). Only JSON additionalContext lands in the agent's context."""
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


def main(argv=None):
    argv = argv if argv is not None else sys.argv

    # PostToolUse(Read) mode: mark a previously-surfaced module diagram as opened. Prints
    # nothing — a PostToolUse hook's stdout never reaches the agent anyway (#2545).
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
        sys.stdout.write(rb.format_report(state, scope, "diagram-remind") + "\n")
        return 0

    try:
        payload = json.load(sys.stdin)
        ti = payload.get("tool_input") or {}
    except Exception:
        return 0

    fp = ti.get("file_path") or ""
    root = os.environ.get("CLAUDE_PROJECT_DIR", ".")

    module = module_of(fp)
    surface = web_surface_of(fp) if not module else None
    if not module and not surface:
        return 0

    key = f"module:{module}" if module else f"web:{surface}"

    # Dedupe per session: the structural point lands once per module, the behaviour point once per
    # surface — not on every field you add or every key you wire.
    session = str(payload.get("session_id") or "s")
    seen_file = os.path.join(
        os.environ.get("TMPDIR", "/tmp"), f"flowos-diagram-remind-{session}.seen"
    )
    try:
        seen = (
            set(open(seen_file, encoding="utf-8").read().split("\n"))
            if os.path.exists(seen_file)
            else set()
        )
    except Exception:
        seen = set()
    if key in seen:
        return 0
    try:
        with open(seen_file, "a", encoding="utf-8") as fh:
            fh.write(key + "\n")
    except Exception:
        pass

    rb_path = rb.state_path(HOOK_NAME, session)
    rb_state = rb.load_state(rb_path)
    if module:
        diagram_path = diagram_path_if_exists(root, module)
        if diagram_path:
            rb.record_surfaced(rb_state, diagram_path)
        else:
            rb.record_untracked(
                rb_state, "structural half fired before the diagram was generated"
            )
    else:
        rb.record_untracked(
            rb_state, "behaviour half (no file to name — see module docstring)"
        )
    rb.save_state(rb_path, rb_state)

    emit(message_for(root, module) if module else behaviour_message_for(surface))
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
