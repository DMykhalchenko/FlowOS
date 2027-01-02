// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Application.Seats;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Adapters;

/// <summary>#14124 — bridges Booking's <see cref="ISlotSeatRule"/> to the kind of the class in Scheduling. A slot that is not found is the caller's «slot not found», not a one-seat class.</summary>
internal sealed class SlotSeatRule(IScheduleSlotRepository slots) : ISlotSeatRule
{
    public async Task<bool> IsOneSeatAsync(SlotId slotId, CancellationToken cancellationToken) =>
        await slots.FindByIdAsync(new ScheduleSlotId(slotId.Value), cancellationToken).ConfigureAwait(false) is { EventType: ScheduleEventType.Individual };
}
