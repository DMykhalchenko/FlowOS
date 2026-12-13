// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Domain.Entities;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// D49-D8 (#7669): a class of two disciplines is two parts (DEC-229); the feed carries the class's own discipline and, apart from it, the one other discipline a part names. Null for a class of one.
internal static class SlotSecondDiscipline
{
    public static string? Of(ScheduleSlot slot) =>
        slot.EffectiveParts
            .Select(p => p.Discipline)
            .FirstOrDefault(d => !string.IsNullOrWhiteSpace(d) && !string.Equals(d, slot.Discipline, StringComparison.OrdinalIgnoreCase));
}
