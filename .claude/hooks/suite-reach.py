#!/usr/bin/env python3
"""PostToolUse(Edit|Write) hook — name the test suites an edited file reaches, before CI does.

flowos-ops#708 part 3, from a concrete failure: a DI registration was added in
`IntegrationsInfrastructureExtensions.cs`, the suite the new tests lived in was run
(Integration.Web, 61 green), and CI then failed on `OrphanedHandlerGuardTests` in the ARCHITECTURE
suite — which refuses a handler registered with no caller. The guard was right and the change was
wrong, but the loop cost a full CI round-trip for something a local hint would have said in seconds.

Nothing local was ever going to say it: the pre-commit gate skips build and test by design, and
correctly — it must stay fast. So this is a hint, not a gate. It never blocks and never runs tests;
it only names which suites this file's neighbours are checked by, so `./dev.ps1` can be pointed at
the right one.

Modelled on canon-remind, which works precisely because it reacts to the FILE TOUCHED rather than to
what the agent typed. Same three properties: non-blocking, deduped per suite-set per session (a
reminder repeated on every keystroke is wallpaper — flowos-ops#2328), fail-open.
"""

import json
import os
import sys

# Path fragment → (suite, why this file reaches it). Every matching rule contributes, because one
# file can genuinely reach several; the first reason per suite wins.
RULES = [
    (
        "Extensions.cs",
        "Architecture",
        "a DI registration is checked by OrphanedHandlerGuardTests — a handler registered with no "
        "caller fails THERE, not in the suite you are editing (this is the #3026 round-trip)",
    ),
    (
        "DependencyInjection",
        "Architecture",
        "registration guards live in the architecture suite",
    ),
    (
        "/Modules/",
        "Architecture",
        "module boundaries are enforced by the architecture suite",
    ),
    ("/Domain/", "Unit", "domain invariants are unit-tested per module"),
    ("/Application/", "Unit", "application handlers are unit-tested"),
    (
        "Migrations/",
        "Integration",
        "the migration suite — CI runs it too when the build node has a reachable container runtime "
        "(flowos-ops#1096: the `test` step's own filter is node-dependent, and it says which case it "
        "took — read the step output, don't assume either way)",
    ),
    (
        "DbContext",
        "Integration",
        "mapping changes surface in the migration and integration suites",
    ),
    (
        "/Infrastructure/",
        "Integration",
        "infrastructure is covered by integration tests",
    ),
    (
        ".razor",
        "Component",
        "a new @inject on a broadly-rendered component must also be registered in FlowOSTestContext, "
        "or every component test rendering it fails",
    ),
    ("src/Web/", "Component", "Blazor surfaces are covered by the component suite"),
]


def suites_for(path):
    """Suites the edited file reaches, with a reason each. Empty when this mapping knows nothing —
    silence is the right answer for a file it has nothing to say about."""
    p = path.replace("\\", "/")
    if "/tests/" in p or not p.endswith((".cs", ".razor")):
        return []

    hits = {}
    for fragment, suite, why in RULES:
        if fragment in p and suite not in hits:
            hits[suite] = why
    return sorted(hits.items())


def message_for(path, hits):
    name = os.path.basename(path.replace("\\", "/"))
    lines = [f"🧪 suites {name} reaches — CI will check these, so check them first:"]
    lines += [f"  • {suite} — {why}" for suite, why in hits]
    lines.append(
        "Run './dev.ps1 ci' (or just that suite) before pushing. A hint, not a gate: the pre-commit "
        "hook skips build/test on purpose to stay fast, so nothing else will say this."
    )
    return "\n".join(lines)


def main():
    try:
        payload = json.load(sys.stdin)
        ti = payload.get("tool_input") or {}
    except Exception:
        return 0

    fp = ti.get("file_path") or ""
    hits = suites_for(fp)
    if not hits:
        return 0

    # Dedupe on the SUITE SET, not the file. The news is "you are now touching code the architecture
    # suite checks"; repeating it for every file in the same area is the noise this project has
    # already removed twice.
    key = ",".join(s for s, _ in hits)
    session = str(payload.get("session_id") or "s")
    state = os.path.join(
        os.environ.get("TMPDIR", "/tmp"), f"flowos-suite-reach-{session}.seen"
    )
    try:
        seen = (
            set(open(state, encoding="utf-8").read().split("\n"))
            if os.path.exists(state)
            else set()
        )
    except Exception:
        seen = set()
    if key in seen:
        return 0
    try:
        with open(state, "a", encoding="utf-8") as fh:
            fh.write(key + "\n")
    except Exception:
        pass

    # A PostToolUse hook's plain stdout does NOT reach the agent — it is shown to the user and
    # dropped (proved live in #2545). The hint only lands as JSON additionalContext.
    json.dump(
        {
            "hookSpecificOutput": {
                "hookEventName": "PostToolUse",
                "additionalContext": message_for(fp, hits),
            }
        },
        sys.stdout,
    )
    sys.stdout.write("\n")
    return 0


if __name__ == "__main__":
    sys.exit(main())
