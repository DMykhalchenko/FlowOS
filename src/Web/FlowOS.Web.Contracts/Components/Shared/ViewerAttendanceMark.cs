// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// #3110 / canon §6c — the viewer's OWN verdict on a past class they booked, projected from the sealed
// occurrence's participant part keyed by the viewer's actor — NEVER inferred from BookingId (booked is
// not attended). `Unknown` is the deliberate merge of "not booked", "no occurrence", and "ended but
// never sealed": all three mean "we hold no attendance verdict for this viewer", so the row falls back to
// the plain «Відбулося». A class nobody ever marked must therefore never read «Пропущено» — that is the
// distinct-case rule (#3110 DoD), enforced here by construction: only a SEALED occurrence yields
// Attended/Missed.
public enum ViewerAttendanceMark
{
    Unknown = 0,
    Attended = 1,
    Missed = 2,
}
