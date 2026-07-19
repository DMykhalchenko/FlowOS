#!/usr/bin/env python3
"""Regression tests for canon-remind.py. Run: python3 canon-remind.test.py

Builds a throwaway repo fixture (a component canon dir + a page with an @page route) and
asserts resolve_canon: component → concrete components path, page → route-based pointer,
.razor.css → fires, non-UI / non-src-Web → None.
"""
import importlib.util
import os
import pathlib
import tempfile

_spec = importlib.util.spec_from_file_location(
    "canon_remind", pathlib.Path(__file__).with_name("canon-remind.py")
)
cr = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(cr)


def run():
    failures = []

    def check(name, cond):
        print(f"  {'✓' if cond else '✗'} {name}")
        if not cond:
            failures.append(name)

    with tempfile.TemporaryDirectory() as root:
        os.makedirs(os.path.join(root, "docs/ui/components/FlowThing"), exist_ok=True)
        os.makedirs(os.path.join(root, "src/Web/FlowOS.Web/Components/Shared"), exist_ok=True)
        os.makedirs(os.path.join(root, "src/Web/FlowOS.Web/Components/Pages"), exist_ok=True)
        comp = "src/Web/FlowOS.Web/Components/Shared/FlowThing.razor"
        page = "src/Web/FlowOS.Web/Components/Pages/CalPage.razor"
        pathlib.Path(root, comp).write_text("<div>thing</div>", encoding="utf-8")
        pathlib.Path(root, page).write_text('@page "/calendar"\n<h1>Cal</h1>', encoding="utf-8")

        m = cr.resolve_canon(root, comp)
        check("component → concrete components path", m and "docs/ui/components/FlowThing/" in m)

        m = cr.resolve_canon(root, page)
        check("page → @page route pointer", m and "/calendar" in m and "flowos canon /calendar" in m)

        m = cr.resolve_canon(root, "src/Web/FlowOS.Web/Components/Shared/FlowThing.razor.css")
        check(".razor.css → fires (component)", m and "FlowThing" in m)

        check("non-UI .cs → None", cr.resolve_canon(root, "src/Modules/Booking/Domain/Class.cs") is None)
        check("non-src-Web .razor → None", cr.resolve_canon(root, "tests/UI/Foo.razor") is None)
        check("page with no @page → best-effort pointer, not crash",
              cr.resolve_canon(root, page.replace("CalPage", "Missing")) is not None)

        # DELIVERY (#2545). Every test above asserted what the hook SAYS; none asserted that anyone
        # HEARS it — and so this suite stayed green through the whole period the hook was mute. A
        # PostToolUse hook's plain stdout never reaches the agent: the user sees it and it is
        # dropped (proved live — the hook printed correctly by hand, and the matching edit delivered
        # nothing). Only JSON additionalContext lands. Guard the channel, not just the words.
        import io
        import json
        import sys as _sys

        # The hook dedupes per surface per session via $TMPDIR/flowos-canon-remind-<id>.seen.
        # Against the real $TMPDIR that memory outlived the run, so this probe delivered on a
        # clean machine and delivered NOTHING on every run after — the suite passed once and
        # failed forever (#3048). Point TMPDIR at the throwaway fixture root: the probe starts
        # undeduped every time, and nothing is left in the real /tmp.
        state_home = os.path.join(root, "tmp")
        os.makedirs(state_home, exist_ok=True)
        payload = {"session_id": "delivery-probe", "tool_input": {"file_path": comp}}
        buf, real_out, real_in = io.StringIO(), _sys.stdout, _sys.stdin
        prev_tmp, prev_root = os.environ.get("TMPDIR"), os.environ.get("CLAUDE_PROJECT_DIR")
        _sys.stdout, _sys.stdin = buf, io.StringIO(json.dumps(payload))
        try:
            os.environ["CLAUDE_PROJECT_DIR"] = root
            os.environ["TMPDIR"] = state_home
            cr.main()
        finally:
            _sys.stdout, _sys.stdin = real_out, real_in
            for key, prev in (("TMPDIR", prev_tmp), ("CLAUDE_PROJECT_DIR", prev_root)):
                if prev is None:
                    os.environ.pop(key, None)
                else:
                    os.environ[key] = prev

        emitted = json.loads(buf.getvalue())
        check("emits JSON, not bare stdout text",
              emitted.get("hookSpecificOutput", {}).get("hookEventName") == "PostToolUse")
        check("delivers the canon as additionalContext",
              "FlowThing" in emitted["hookSpecificOutput"]["additionalContext"])

        # #3048: assert the containment directly, so a future change that writes to the
        # real /tmp again fails here instead of quietly making the suite non-idempotent.
        check("hook state stays inside the fixture, not the real /tmp",
              any(f.startswith("flowos-canon-remind-") for f in os.listdir(state_home))
              and not os.path.exists(os.path.join(
                  prev_tmp or "/tmp", "flowos-canon-remind-delivery-probe.seen")))

    print(f"\n{9 - len(failures)}/9 passed")
    return 1 if failures else 0


if __name__ == "__main__":
    import sys
    sys.exit(run())
