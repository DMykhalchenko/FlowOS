#!/usr/bin/env python3
"""Tests for diagram-remind.py — run: python3 .claude/hooks/diagram-remind.test.py"""
import importlib.util
import os
import sys

spec = importlib.util.spec_from_file_location(
    "diagram_remind", os.path.join(os.path.dirname(__file__), "diagram-remind.py"))
dr = importlib.util.module_from_spec(spec)
spec.loader.exec_module(dr)

FAILED = []


def check(name, cond):
    if not cond:
        FAILED.append(name)


# It fires on a module's DOMAIN — that is where sibling aggregates live and diverge.
check("domain entity", dr.module_of(
    "src/Modules/Scheduling/FlowOS.Modules.Scheduling.Domain/Entities/ScheduleSlot.cs") == "Scheduling")
check("domain value object", dr.module_of(
    "src/Modules/Practitioner/FlowOS.Modules.Practitioner.Domain/HostFacet/GeoCoordinates.cs") == "Practitioner")
check("windows separators", dr.module_of(
    r"src\Modules\Booking\FlowOS.Modules.Booking.Domain\Entities\Booking.cs") == "Booking")

# It stays quiet everywhere else: application/infrastructure carry no aggregates to compare, and a
# reminder that fires on everything is a reminder nobody reads.
check("application is silent", dr.module_of(
    "src/Modules/Scheduling/FlowOS.Modules.Scheduling.Application/Commands/CreateScheduleSlotCommand.cs") is None)
check("infrastructure is silent", dr.module_of(
    "src/Modules/Scheduling/FlowOS.Modules.Scheduling.Infrastructure/Persistence/SchedulingDbContext.cs") is None)
check("web is silent", dr.module_of("src/Web/FlowOS.Web/Feed/DiscoveryFeedSource.cs") is None)
check("tests are silent", dr.module_of(
    "tests/Unit/FlowOS.Tests.Unit.Scheduling.Domain/ScheduleSlotTests.cs") is None)
check("non-cs is silent", dr.module_of(
    "src/Modules/Scheduling/FlowOS.Modules.Scheduling.Domain/README.md") is None)

# The message names the module and the one thing to look for.
msg = dr.message_for(".", "Scheduling")
check("names the module", "Scheduling" in msg)
check("names the divergence", "DIVERGE" in msg)
check("cites the real evidence", "#2507" in msg and "#2530" in msg)

# --- the behaviour half (#2545) -------------------------------------------------------------
# It fires on the Web surfaces that hang an action on a row or decide what a row can ever show —
# the edits where a domain rule gets ASSUMED, and where the structural half above stays silent.
check("detail sheet", dr.web_surface_of(
    "src/Web/FlowOS.Web/Components/Shared/OrderDetail.razor") == "OrderDetail.razor")
check("web client", dr.web_surface_of(
    "src/Web/FlowOS.Web/Booking/BookingAdminClient.cs") == "BookingAdminClient.cs")
check("feed source", dr.web_surface_of(
    "src/Web/FlowOS.Web/Feed/DiscoveryFeedSource.cs") == "DiscoveryFeedSource.cs")
check("windows separators", dr.web_surface_of(
    r"src\Web\FlowOS.Web\Components\Shared\SlotDetail.razor") == "SlotDetail.razor")

# It stays quiet on Web surfaces that assert no rule — a page that only lists, a stylesheet.
check("plain page is silent", dr.web_surface_of("src/Web/FlowOS.Web/Components/Pages/Home.razor") is None)
check("stylesheet is silent", dr.web_surface_of(
    "src/Web/FlowOS.Web/Components/Shared/OrderDetail.razor.css") is None)
check("domain is not a web surface", dr.web_surface_of(
    "src/Modules/Booking/FlowOS.Modules.Booking.Domain/Entities/Booking.cs") is None)

# The two halves never both fire for one edit: a Domain file is never a Web action surface.
check("halves are disjoint", dr.module_of("src/Web/FlowOS.Web/Booking/BookingAdminClient.cs") is None)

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
import io
import json as _json

buf, real = io.StringIO(), sys.stdout
sys.stdout = buf
try:
    dr.emit("hello")
finally:
    sys.stdout = real
payload = _json.loads(buf.getvalue())
check("emits json, not bare text", isinstance(payload, dict))
check("addresses PostToolUse", payload["hookSpecificOutput"]["hookEventName"] == "PostToolUse")
check("delivers as additionalContext", payload["hookSpecificOutput"]["additionalContext"] == "hello")

if FAILED:
    print("FAILED:", ", ".join(FAILED))
    sys.exit(1)
print("all diagram-remind tests passed")
