#!/usr/bin/env python3
"""Regression tests for context-surface.py. Run: python3 context-surface.test.py

Uses a synthetic index (the real one lives under .tmp, not committed). The synthetic
index deliberately reproduces the SHAPE of the real one, because that shape is what
caused #3028: many documents sharing structural path tokens (`docs`, `architecture`,
`domain`, `adr`, `trc`) that say nothing about their topic. A four-entry fixture cannot
express the bug — IDF only means anything against a realistic document frequency — so
the fixture is built to scale, with a handful of genuinely distinctive documents seeded
among the noise.

Pinned contract: structural words surface NOTHING, distinctive words surface their own
document, a component's canon is reachable by the words a human uses for it, entries do
not repeat prompt after prompt, and the hit-rate signal counts what was actually read.
"""
import importlib.util
import json
import pathlib
import sys

_spec = importlib.util.spec_from_file_location(
    "context_surface", pathlib.Path(__file__).with_name("context-surface.py")
)
cs = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(cs)


def _noise(n):
    """n documents that share structural tokens and differ only by an opaque id — the
    population that made the old scorer emit the same eight pointers on every prompt."""
    out = []
    for i in range(n):
        out.append({
            "path": f"docs/architecture/domain/blueprint-{i:03d}.md",
            "title": f"Domain Architecture Blueprint {i:03d}",
            "flowosArea": "architecture", "relevantTo": ["architecture", "domain"],
            "sourceOfTruthRank": 1 if i % 4 == 0 else 3,
            "traceIds": [f"TRC-ARCH-{i:03d}"],
        })
    return out


INDEX = _noise(200) + [
    {"path": "docs/architecture/domain/scheduling-booking-blueprint.md",
     "title": "Scheduling, Booking, Availability, Waitlist Backend Blueprint",
     "flowosArea": "domain", "relevantTo": ["domain"], "sourceOfTruthRank": 1, "traceIds": []},
    {"path": "docs/architecture/deployment.md", "title": "Deployment",
     "flowosArea": "architecture", "relevantTo": ["architecture"], "sourceOfTruthRank": 1, "traceIds": []},
    {"path": "docs/ui/components/SettingsCategoryDrum/spec.md",
     "title": "SettingsCategoryDrum component spec",
     "flowosArea": "ui", "relevantTo": ["ui"], "sourceOfTruthRank": 3, "traceIds": []},
    {"path": "docs/operations/liqpay-setup.md", "title": "LiqPay setup",
     "flowosArea": "operations", "relevantTo": ["operations"], "sourceOfTruthRank": 3, "traceIds": []},
]


def paths(hits):
    return [e["path"] for _s, _r, e in hits]


def run():
    failures = []

    def check(name, cond):
        print(f"  {'✓' if cond else '✗'} {name}")
        if not cond:
            failures.append(name)

    # ── #3028: the block must be silent when it has nothing to say ──────────────────
    # A structural token matches most of the index and discriminates nothing. Before the
    # IDF rewrite each of these emitted a full eight-pointer block on the real index.
    for word in ("docs", "architecture", "domain", "blueprint"):
        check(f"structural word {word!r} → silent", cs.rank_entries(word, INDEX) == [])

    # Several generic words together must not sum their way over the threshold either.
    check("many structural words → still silent",
          cs.rank_entries("docs architecture domain blueprint trc", INDEX) == [])

    # ── distinctive words still surface their document ──────────────────────────────
    hits = cs.rank_entries("add a waitlist when the class is full", INDEX)
    check("waitlist prompt → booking blueprint first",
          paths(hits)[:1] == ["docs/architecture/domain/scheduling-booking-blueprint.md"])

    hits = cs.rank_entries("liqpay prepay fails on staging", INDEX)
    check("one highly distinctive token is enough",
          "docs/operations/liqpay-setup.md" in paths(hits))

    # A CamelCase component name must be reachable by the words a human types for it.
    hits = cs.rank_entries("the settings drum label wraps onto a second line", INDEX)
    check("human wording → CamelCase component canon",
          "docs/ui/components/SettingsCategoryDrum/spec.md" in paths(hits))

    # ── the rank boost breaks ties; it must not promote an off-topic doc ────────────
    # deployment.md is rank-1; the drum spec is rank-3. On a drum prompt the rank-1 doc
    # must not appear at all — the old flat +5 was what put architecture ADRs onto CSS
    # and systemd work.
    check("rank-1 boost cannot promote an unrelated doc",
          "docs/architecture/deployment.md" not in paths(
              cs.rank_entries("the settings drum label wraps", INDEX)))

    # ── filler ──────────────────────────────────────────────────────────────────────
    check("filler prompt → nothing", cs.rank_entries("да, давай продовжуй", INDEX) == [])
    check("empty prompt → nothing", cs.rank_entries("", INDEX) == [])

    # ── repetition cap: a pointer already shown is not shown again ──────────────────
    prompt = "add a waitlist when the class is full"
    first = cs.rank_entries(prompt, INDEX)
    again = cs.rank_entries(prompt, INDEX, suppressed={p for p in paths(first)})
    check("suppressed paths do not resurface",
          not (set(paths(again)) & set(paths(first))))

    state = {"recent": [], "surfaced": {}}
    for _ in range(cs.REPEAT_WINDOW + 2):
        cs.record_surfaced(state, ["docs/architecture/deployment.md"])
    check("repeat window is bounded", len(state["recent"]) == cs.REPEAT_WINDOW)

    # ── hit-rate signal ─────────────────────────────────────────────────────────────
    state = {"recent": [], "surfaced": {}}
    cs.record_surfaced(state, ["docs/architecture/deployment.md", "docs/operations/liqpay-setup.md"])
    check("a read of a surfaced pointer is counted",
          cs.record_read(state, "/abs/repo/docs/architecture/deployment.md") is True)
    check("a read of an unsurfaced file is not counted",
          cs.record_read(state, "/abs/repo/src/Web/Program.cs") is False)
    check("report states the ratio", "1/2" in cs.format_report(state))

    # ── fail-open: a corrupt state file must never reach the user's prompt ──────────
    # A wrong-typed `recent` used to survive setdefault and throw on the next append,
    # surfacing a traceback and exiting 1 on an ordinary prompt.
    for bad in ({"recent": "notalist", "surfaced": {}},
                {"recent": [None, "x"], "surfaced": "nope"},
                ["not", "a", "dict"],
                {"surfaced": {"docs/a.md": "not-a-dict"}}):
        tmp = pathlib.Path(__file__).with_name(".context-surface-badstate.tmp.json")
        tmp.write_text(json.dumps(bad), encoding="utf-8")
        try:
            state = cs.load_state(str(tmp))
            cs.record_surfaced(state, ["docs/a.md"])
            cs.record_read(state, "/repo/docs/a.md")
            cs.suppressed_paths(state)
            cs.format_report(state)
            ok = True
        except Exception:
            ok = False
        finally:
            tmp.unlink(missing_ok=True)
        check(f"corrupt state {str(bad)[:28]}… → no throw", ok)

    # An unreadable/missing state path degrades to empty rather than raising.
    check("missing state file → empty state",
          cs.load_state("/nonexistent/dir/state.json") == {"recent": [], "surfaced": {}})

    total = 21
    print(f"\n{total - len(failures)}/{total} passed")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
