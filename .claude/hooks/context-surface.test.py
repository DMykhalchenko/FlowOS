#!/usr/bin/env python3
"""Regression tests for context-surface.py. Run: python3 context-surface.test.py

Uses a synthetic index (the real one lives under .tmp, not committed) to pin the
scoring contract: relevant prompts surface the right entries rank-1-first, filler
prompts surface nothing, and a strong rank-3 match still beats a weak rank-1.
"""
import importlib.util
import pathlib
import sys

_spec = importlib.util.spec_from_file_location(
    "context_surface", pathlib.Path(__file__).with_name("context-surface.py")
)
cs = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(cs)

INDEX = [
    {"path": "docs/architecture/domain/scheduling-booking-blueprint.md",
     "title": "Scheduling, Booking, Availability, Waitlist Backend Blueprint",
     "flowosArea": "domain", "relevantTo": ["domain"], "sourceOfTruthRank": 1, "traceIds": []},
    {"path": "docs/architecture/deployment.md", "title": "Deployment",
     "flowosArea": "architecture", "relevantTo": ["architecture"], "sourceOfTruthRank": 1, "traceIds": []},
    {"path": "docs/ui/pages/calendar/spec.md", "title": "Calendar home page spec",
     "flowosArea": "ui", "relevantTo": ["ui"], "sourceOfTruthRank": 3, "traceIds": ["TRC-CALENDAR-001"]},
    {"path": "docs/ui/components/FlowButton/spec.md", "title": "FlowButton component spec",
     "flowosArea": "ui", "relevantTo": ["ui"], "sourceOfTruthRank": 3, "traceIds": []},
]


def paths(hits):
    return [e["path"] for _s, _r, e in hits]


def run():
    failures = []

    def check(name, cond):
        print(f"  {'✓' if cond else '✗'} {name}")
        if not cond:
            failures.append(name)

    # A booking/scheduling prompt surfaces the domain blueprint.
    hits = cs.rank_entries("add a booking availability waitlist to the scheduling backend", INDEX)
    check("scheduling prompt → booking blueprint first",
          paths(hits) and paths(hits)[0] == "docs/architecture/domain/scheduling-booking-blueprint.md")

    # A deploy prompt surfaces deployment.md.
    hits = cs.rank_entries("the staging deployment pipeline is failing", INDEX)
    check("deploy prompt → deployment.md", "docs/architecture/deployment.md" in paths(hits))

    # A calendar prompt surfaces the calendar spec (rank-3, but strong match) — a weak
    # rank-1 must not bury a strong topical rank-3.
    hits = cs.rank_entries("fix the calendar page spec", INDEX)
    check("calendar prompt → calendar spec surfaced", "docs/ui/pages/calendar/spec.md" in paths(hits))

    # Filler / no-overlap prompt surfaces nothing.
    check("filler prompt → nothing", cs.rank_entries("да, давай продовжуй", INDEX) == [])

    # Empty prompt → nothing.
    check("empty prompt → nothing", cs.rank_entries("", INDEX) == [])

    print(f"\n{5 - len(failures)}/5 passed")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(run())
