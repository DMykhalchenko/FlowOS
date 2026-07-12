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

if FAILED:
    print("FAILED:", ", ".join(FAILED))
    sys.exit(1)
print("all diagram-remind tests passed")
