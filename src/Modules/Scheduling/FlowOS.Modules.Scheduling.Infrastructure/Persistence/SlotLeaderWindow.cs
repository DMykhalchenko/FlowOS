// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence;

// DEC-384 item 3 / #7345 — one row per (slot, part) that has a leader: the person and the window of THEIR part, so one exclusion constraint answers
// «is this person already committed then» for every class alike (a class of one part is one row over its whole time). It is a projection of
// ScheduleSlot.EffectiveParts, rewritten by SchedulingDbContext.SaveChangesAsync in the SAME transaction as the slot, never written by a handler:
// a cancelled class, a class with no studio (#4952) and a part with no leader have no row, which is what «conflicts with nobody» means.
internal sealed class SlotLeaderWindow
{
    // The slot's own id type, with the slot's own converter, so a query can say `w.SlotId == s.Id` and EF translates it (a `.Value` of the converted id inside a subquery it cannot).
    public ScheduleSlotId SlotId { get; set; }

    public int PartOrder { get; set; }

    public Guid TenantId { get; set; }

    public Guid InstructorId { get; set; }

    public DateTimeOffset StartUtc { get; set; }

    public DateTimeOffset EndUtc { get; set; }
}
