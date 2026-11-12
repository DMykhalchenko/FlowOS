// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Application.Imports;

// Google v2 G1 (#10255) — one DTSTART / DTEND / EXDATE / RECURRENCE-ID value of an .ics file, kept as the file wrote it:
// a wall-clock reading plus WHERE that reading is meant (UTC, a named zone, or floating — the importing studio's own).
// Nothing is resolved to an instant here; the handler does that, so a recurring class keeps its wall-clock hour across a DST change.
public readonly record struct IcsTime(DateTime Local, string? TzId, bool IsUtc, bool IsDateOnly);
