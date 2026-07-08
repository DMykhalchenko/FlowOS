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

    print(f"\n{6 - len(failures)}/6 passed")
    return 1 if failures else 0


if __name__ == "__main__":
    import sys
    sys.exit(run())
