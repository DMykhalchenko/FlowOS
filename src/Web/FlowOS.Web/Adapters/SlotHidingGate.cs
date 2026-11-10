// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Booking.Application.Hiding;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Hiding;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Adapters;

/// <summary>
/// #10012, DEC-139 — bridges Booking's <see cref="ISlotHidingGate"/> to Scheduling's hiding read. It asks the SAME filter the public lists use (<see cref="HiddenSlotFilter"/> at <see cref="HidingLevels.Everywhere"/>),
/// so «left out of the list» and «cannot be booked» can not drift apart. Lives in the web host, the only layer that may reference both modules.
/// </summary>
internal sealed class SlotHidingGate : ISlotHidingGate
{
    private readonly IScheduleSlotRepository _slots;
    private readonly ISchedulingHiddenActors _hiddenActors;
    private readonly IStudioInstructorRepository _instructors;

    public SlotHidingGate(IScheduleSlotRepository slots, ISchedulingHiddenActors hiddenActors, IStudioInstructorRepository instructors)
    {
        _slots = slots;
        _hiddenActors = hiddenActors;
        _instructors = instructors;
    }

    public async Task<bool> IsHiddenAsync(SlotId slotId, CancellationToken cancellationToken)
    {
        // Not seeded reads as «nobody hidden» here, on purpose — see ISlotHidingGate.
        if (!(await _hiddenActors.GetAsync(HidingLevels.Everywhere, cancellationToken).ConfigureAwait(false)).Ready)
            return false;

        var slot = await _slots.FindByIdAsync(new ScheduleSlotId(slotId.Value), cancellationToken).ConfigureAwait(false);
        if (slot is null)
            return false;

        var visible = await HiddenSlotFilter.WithoutHiddenAsync([slot], _hiddenActors, _instructors, cancellationToken).ConfigureAwait(false);
        return visible.Count == 0;
    }
}
