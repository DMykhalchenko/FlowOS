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
    total = [0]

    def check(name, cond):
        total[0] += 1
        print(f"  {'✓' if cond else '✗'} {name}")
        if not cond:
            failures.append(name)

    with tempfile.TemporaryDirectory() as root:
        os.makedirs(os.path.join(root, "docs/ui/components/FlowThing"), exist_ok=True)
        os.makedirs(
            os.path.join(root, "src/Web/FlowOS.Web/Components/Shared"), exist_ok=True
        )
        os.makedirs(
            os.path.join(root, "src/Web/FlowOS.Web/Components/Pages"), exist_ok=True
        )
        comp = "src/Web/FlowOS.Web/Components/Shared/FlowThing.razor"
        page = "src/Web/FlowOS.Web/Components/Pages/CalPage.razor"
        pathlib.Path(root, comp).write_text("<div>thing</div>", encoding="utf-8")
        pathlib.Path(root, page).write_text(
            '@page "/calendar"\n<h1>Cal</h1>', encoding="utf-8"
        )
        pathlib.Path(root, "docs/ui/components/FlowThing/spec.md").write_text(
            "# FlowThing", encoding="utf-8"
        )

        m, path = cr.resolve_canon(root, comp)
        check(
            "component → concrete components path",
            m and "docs/ui/components/FlowThing/" in m,
        )
        check(
            "component → trackable spec.md path",
            path == "docs/ui/components/FlowThing/spec.md",
        )

        m, path = cr.resolve_canon(root, page)
        check(
            "page → @page route pointer",
            m and "/calendar" in m and "flowos canon /calendar" in m,
        )
        check(
            "page with no spec.md on disk → untrackable (None), not a guessed path",
            path is None,
        )

        # D44-A4/T1 — the board and where its ID goes.
        os.makedirs(os.path.join(root, "docs/ui/redesign"), exist_ok=True)
        pathlib.Path(
            root, "docs/ui/redesign/flowos-screen-map-2026-10-13.md"
        ).write_text(
            "| ID | Доска | Форм-фактор | Экран |\n|---|---|---|---|\n"
            "| W9-99 | FlowThing | телефон | Тест |\n",
            encoding="utf-8",
        )
        m, _ = cr.resolve_canon(root, comp)
        check(
            "surface with a board → names the ID, the file and Trace IDs",
            "W9-99 (FlowThing.html)" in m and "Trace IDs" in m,
        )
        m, _ = cr.resolve_canon(root, page)
        check(
            "surface with no board → points at the map, names no invented board",
            "No board named CalPage" in m and "W9-99" not in m,
        )

        os.makedirs(os.path.join(root, "docs/ui/pages/calendar"), exist_ok=True)
        pathlib.Path(root, "docs/ui/pages/calendar/spec.md").write_text(
            "# Calendar", encoding="utf-8"
        )
        m, path = cr.resolve_canon(root, page)
        check(
            "page → trackable spec.md path once one exists on disk",
            path == "docs/ui/pages/calendar/spec.md",
        )

        m, _ = cr.resolve_canon(
            root, "src/Web/FlowOS.Web/Components/Shared/FlowThing.razor.css"
        )
        check(".razor.css → fires (component)", m and "FlowThing" in m)

        check(
            "non-UI .cs → None",
            cr.resolve_canon(root, "src/Modules/Booking/Domain/Class.cs")
            == (None, None),
        )
        check(
            "non-src-Web .razor → None",
            cr.resolve_canon(root, "tests/UI/Foo.razor") == (None, None),
        )
        m, path = cr.resolve_canon(root, page.replace("CalPage", "Missing"))
        check("page with no @page → best-effort pointer, not crash", m is not None)
        check("page with no @page → untrackable", path is None)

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
        prev_tmp, prev_root = (
            os.environ.get("TMPDIR"),
            os.environ.get("CLAUDE_PROJECT_DIR"),
        )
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
        check(
            "emits JSON, not bare stdout text",
            emitted.get("hookSpecificOutput", {}).get("hookEventName") == "PostToolUse",
        )
        check(
            "delivers the canon as additionalContext",
            "FlowThing" in emitted["hookSpecificOutput"]["additionalContext"],
        )

        # #3048: assert the containment directly, so a future change that writes to the
        # real /tmp again fails here instead of quietly making the suite non-idempotent.
        check(
            "hook state stays inside the fixture, not the real /tmp",
            any(f.startswith("flowos-canon-remind-") for f in os.listdir(state_home))
            and not os.path.exists(
                os.path.join(
                    prev_tmp or "/tmp", "flowos-canon-remind-delivery-probe.seen"
                )
            ),
        )

        # READ-BACK (flowos-ops#955), driven as real SUBPROCESSES so the fail-open guard inside
        # `if __name__ == "__main__"` is actually reached — importlib never executes that block
        # (same reasoning as context-surface.test.py's delivery section).
        import subprocess
        import sys as _sys2

        HOOK = pathlib.Path(__file__).with_name("canon-remind.py")
        env = dict(os.environ, CLAUDE_PROJECT_DIR=root, TMPDIR=state_home)

        def hook(payload, argv_extra=None):
            return subprocess.run(
                [_sys2.executable, str(HOOK), *(argv_extra or [])],
                input=json.dumps(payload),
                capture_output=True,
                text=True,
                env=env,
            )

        # The probe above already fired the hook once (session "delivery-probe") and — per the
        # spec.md now on disk for FlowThing — recorded docs/ui/components/FlowThing/spec.md as
        # surfaced-but-unread. Mark it read.
        r = hook(
            {
                "session_id": "delivery-probe",
                "tool_input": {
                    "file_path": os.path.join(
                        root, "docs/ui/components/FlowThing/spec.md"
                    )
                },
            },
            ["--record-read"],
        )
        check("--record-read subprocess exits clean", r.returncode == 0)

        report = hook({}, ["--report", "delivery-probe"]).stdout
        check(
            "--report shows the surfaced path as READ",
            "READ " in report and "docs/ui/components/FlowThing/spec.md" in report,
        )

        # A Bash-opened canon path marks too (FlowOS#4716). Same wiring, different tool:
        # the readback measures whether the canon reached the agent, and `cat docs/…/spec.md`
        # delivers it exactly as the Read tool does. Its own control is the "unread-probe"
        # case below, which stays unread with no marking call at all.
        hook({"session_id": "bash-probe", "tool_input": {"file_path": comp}})
        hook(
            {
                "session_id": "bash-probe",
                "cwd": root,
                "tool_name": "Bash",
                "tool_input": {"command": "cat docs/ui/components/FlowThing/spec.md"},
            },
            ["--record-read"],
        )
        check(
            "a canon path opened with `cat` is marked READ",
            "READ " in hook({}, ["--report", "bash-probe"]).stdout,
        )

        # THE CONTROL (acceptance criterion: "removing the recording call and the test goes
        # red"). Prove the marker is load-bearing by NOT calling --record-read for a second,
        # otherwise-identical firing, and checking the report still shows it unread.
        r2 = hook({"session_id": "unread-probe", "tool_input": {"file_path": comp}})
        check("second firing (no --record-read call) recorded", r2.returncode == 0)
        report2 = hook({}, ["--report", "unread-probe"]).stdout
        check(
            "without --record-read the path stays unread — proves the marker is load-bearing",
            "READ " not in report2
            and "docs/ui/components/FlowThing/spec.md" in report2,
        )

        # diagram-remind's behaviour half has no file to name; canon-remind's equivalent is a
        # page whose route resolves but whose spec.md does not exist on disk (Missing.razor,
        # asserted above via resolve_canon) — that firing must be counted, not silently dropped
        # from the report.
        missing_page = "src/Web/FlowOS.Web/Components/Pages/Missing.razor"
        pathlib.Path(root, missing_page).write_text(
            '@page "/nowhere"\n<h1>?</h1>', encoding="utf-8"
        )
        hook(
            {"session_id": "untracked-probe", "tool_input": {"file_path": missing_page}}
        )
        report3 = hook({}, ["--report", "untracked-probe"]).stdout
        check(
            "an unresolvable canon path is counted, not folded into the read ratio",
            "firing(s) named no trackable file" in report3,
        )

        # Fail-open, reached only via the real __main__ guard (importlib never executes it).
        r4 = subprocess.run(
            [_sys2.executable, str(HOOK), "--record-read"],
            input="{ not json",
            capture_output=True,
            text=True,
            env=env,
        )
        check("fail-open: malformed --record-read payload → exit 0", r4.returncode == 0)

    print(f"\n{total[0] - len(failures)}/{total[0]} passed")
    return 1 if failures else 0


if __name__ == "__main__":
    import sys

    sys.exit(run())
