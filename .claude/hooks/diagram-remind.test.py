#!/usr/bin/env python3
"""Tests for diagram-remind.py — run: python3 .claude/hooks/diagram-remind.test.py"""

import importlib.util
import io
import json
import os
import pathlib
import subprocess
import sys
import tempfile

spec = importlib.util.spec_from_file_location(
    "diagram_remind", os.path.join(os.path.dirname(__file__), "diagram-remind.py")
)
dr = importlib.util.module_from_spec(spec)
spec.loader.exec_module(dr)

FAILED = []


def check(name, cond):
    if not cond:
        FAILED.append(name)


# It fires on a module's DOMAIN — that is where sibling aggregates live and diverge.
check(
    "domain entity",
    dr.module_of(
        "src/Modules/Scheduling/FlowOS.Modules.Scheduling.Domain/Entities/ScheduleSlot.cs"
    )
    == "Scheduling",
)
check(
    "domain value object",
    dr.module_of(
        "src/Modules/Practitioner/FlowOS.Modules.Practitioner.Domain/HostFacet/GeoCoordinates.cs"
    )
    == "Practitioner",
)
check(
    "windows separators",
    dr.module_of(
        r"src\Modules\Booking\FlowOS.Modules.Booking.Domain\Entities\Booking.cs"
    )
    == "Booking",
)

# It stays quiet everywhere else: application/infrastructure carry no aggregates to compare, and a
# reminder that fires on everything is a reminder nobody reads.
check(
    "application is silent",
    dr.module_of(
        "src/Modules/Scheduling/FlowOS.Modules.Scheduling.Application/Commands/CreateScheduleSlotCommand.cs"
    )
    is None,
)
check(
    "infrastructure is silent",
    dr.module_of(
        "src/Modules/Scheduling/FlowOS.Modules.Scheduling.Infrastructure/Persistence/SchedulingDbContext.cs"
    )
    is None,
)
check(
    "web is silent",
    dr.module_of("src/Web/FlowOS.Web/Feed/DiscoveryFeedSource.cs") is None,
)
check(
    "tests are silent",
    dr.module_of("tests/Unit/FlowOS.Tests.Unit.Scheduling.Domain/ScheduleSlotTests.cs")
    is None,
)
check(
    "non-cs is silent",
    dr.module_of("src/Modules/Scheduling/FlowOS.Modules.Scheduling.Domain/README.md")
    is None,
)

# The message names the module and the one thing to look for.
msg = dr.message_for(".", "Scheduling")
check("names the module", "Scheduling" in msg)
check("names the divergence", "DIVERGE" in msg)
check("cites the real evidence", "#2507" in msg and "#2530" in msg)

# --- the behaviour half (#2545) -------------------------------------------------------------
# It fires on the Web surfaces that hang an action on a row or decide what a row can ever show —
# the edits where a domain rule gets ASSUMED, and where the structural half above stays silent.
check(
    "detail sheet",
    dr.web_surface_of("src/Web/FlowOS.Web/Components/Shared/OrderDetail.razor")
    == "OrderDetail.razor",
)
check(
    "web client",
    dr.web_surface_of("src/Web/FlowOS.Web/Booking/BookingAdminClient.cs")
    == "BookingAdminClient.cs",
)
check(
    "feed source",
    dr.web_surface_of("src/Web/FlowOS.Web/Feed/DiscoveryFeedSource.cs")
    == "DiscoveryFeedSource.cs",
)
check(
    "windows separators",
    dr.web_surface_of(r"src\Web\FlowOS.Web\Components\Shared\SlotDetail.razor")
    == "SlotDetail.razor",
)

# It stays quiet on Web surfaces that assert no rule — a page that only lists, a stylesheet.
check(
    "plain page is silent",
    dr.web_surface_of("src/Web/FlowOS.Web/Components/Pages/Home.razor") is None,
)
check(
    "stylesheet is silent",
    dr.web_surface_of("src/Web/FlowOS.Web/Components/Shared/OrderDetail.razor.css")
    is None,
)
check(
    "domain is not a web surface",
    dr.web_surface_of(
        "src/Modules/Booking/FlowOS.Modules.Booking.Domain/Entities/Booking.cs"
    )
    is None,
)

# The two halves never both fire for one edit: a Domain file is never a Web action surface.
check(
    "halves are disjoint",
    dr.module_of("src/Web/FlowOS.Web/Booking/BookingAdminClient.cs") is None,
)

# The behaviour message must carry the scars, not just the rule — a rule with no scar attached is
# the ritual this hook exists to kill (#2536).
bmsg = dr.behaviour_message_for("OrderDetail.razor")
check("behaviour names the surface", "OrderDetail.razor" in bmsg)
check("behaviour cites the scar", "#2520" in bmsg)
check("behaviour names the hidden filter", ".Where(" in bmsg)
check("behaviour demands a live run", "live database" in bmsg)
check("behaviour rejects the screenshot", "screenshot" in bmsg)

# --- delivery (#2545) ------------------------------------------------------------------------
# The whole hook was mute: a PostToolUse hook's plain stdout never reaches the agent — the user
# sees it and it is dropped. Only JSON additionalContext lands. Guard the channel, or a future
# refactor back to sys.stdout.write() would restore the silence and nothing would notice.
buf, real = io.StringIO(), sys.stdout
sys.stdout = buf
try:
    dr.emit("hello")
finally:
    sys.stdout = real
payload = json.loads(buf.getvalue())
check("emits json, not bare text", isinstance(payload, dict))
check(
    "addresses PostToolUse",
    payload["hookSpecificOutput"]["hookEventName"] == "PostToolUse",
)
check(
    "delivers as additionalContext",
    payload["hookSpecificOutput"]["additionalContext"] == "hello",
)

# --- read-back (flowos-ops#955), driven as real SUBPROCESSES ---------------------------------
# So the fail-open guard inside `if __name__ == "__main__"` is actually reached — importlib
# never executes that block (same reasoning as context-surface.test.py's delivery section).
HOOK = pathlib.Path(__file__).with_name("diagram-remind.py")

with tempfile.TemporaryDirectory() as root:
    state_home = os.path.join(root, "tmp")
    os.makedirs(state_home, exist_ok=True)
    env = dict(os.environ, CLAUDE_PROJECT_DIR=root, TMPDIR=state_home)
    domain_file = "src/Modules/Scheduling/FlowOS.Modules.Scheduling.Domain/Entities/ScheduleSlot.cs"
    os.makedirs(os.path.join(root, os.path.dirname(domain_file)), exist_ok=True)
    pathlib.Path(root, domain_file).write_text(
        "class ScheduleSlot {}", encoding="utf-8"
    )

    def hook(session, fp, argv_extra=None, input_override=None):
        payload = {"session_id": session, "tool_input": {"file_path": fp}}
        return subprocess.run(
            [sys.executable, str(HOOK), *(argv_extra or [])],
            input=input_override if input_override is not None else json.dumps(payload),
            capture_output=True,
            text=True,
            env=env,
        )

    # Structural half, diagram NOT YET generated → untracked (no file exists to read).
    hook("s-notgen", domain_file)
    report = hook("s-notgen", "", ["--report", "s-notgen"]).stdout
    check(
        "structural half before generation → untracked, not a guessed path",
        "firing(s) named no trackable file" in report
        and "structural half fired before" in report,
    )

    # Structural half, diagram GENERATED → trackable, and the marker is load-bearing.
    diagram_dir = os.path.join(root, ".tmp/flowos/diagrams/modules")
    os.makedirs(diagram_dir, exist_ok=True)
    pathlib.Path(diagram_dir, "Scheduling.mmd").write_text(
        "classDiagram", encoding="utf-8"
    )

    hook("s-gen", domain_file)
    report = hook("s-gen", "", ["--report", "s-gen"]).stdout
    check(
        "structural half after generation → trackable path surfaced",
        ".tmp/flowos/diagrams/modules/Scheduling.mmd" in report
        and "READ " not in report,
    )

    r = hook(
        "s-gen",
        os.path.join(root, ".tmp/flowos/diagrams/modules/Scheduling.mmd"),
        ["--record-read"],
    )
    check("--record-read subprocess exits clean", r.returncode == 0)
    report = hook("s-gen", "", ["--report", "s-gen"]).stdout
    check("--report reflects the read after --record-read", "READ " in report)

    # CONTROL (acceptance criterion: "removing the recording call and the test goes red") — an
    # otherwise-identical firing with NO --record-read call must stay unread in the report.
    hook("s-unread", domain_file)
    report = hook("s-unread", "", ["--report", "s-unread"]).stdout
    check(
        "without --record-read the diagram path stays unread",
        "READ " not in report
        and ".tmp/flowos/diagrams/modules/Scheduling.mmd" in report,
    )

    # Behaviour half names no file at all — must be counted as fired, never folded into the ratio.
    surface_file = "src/Web/FlowOS.Web/Feed/DiscoveryFeedSource.cs"
    os.makedirs(os.path.join(root, os.path.dirname(surface_file)), exist_ok=True)
    pathlib.Path(root, surface_file).write_text(
        "class DiscoveryFeedSource {}", encoding="utf-8"
    )
    hook("behaviour", surface_file)
    report = hook("behaviour", "", ["--report", "behaviour"]).stdout
    check(
        "behaviour half is counted as an untracked firing, honestly labelled",
        "behaviour half (no file to name" in report
        and "no trackable path was ever named" in report,
    )

    # Fail-open, reached only via the real __main__ guard (importlib never executes it).
    r = subprocess.run(
        [sys.executable, str(HOOK), "--record-read"],
        input="{ not json",
        capture_output=True,
        text=True,
        env=env,
    )
    check("fail-open: malformed --record-read payload → exit 0", r.returncode == 0)

if FAILED:
    print("FAILED:", ", ".join(FAILED))
    sys.exit(1)
print("all diagram-remind tests passed")
