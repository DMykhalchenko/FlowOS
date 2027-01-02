// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Seats;

/// <summary>
/// #14124 — whether the class of a slot is one seat however it is attended. DEC-233 gives the online side of a hybrid class no limit; an individual class is for one person (INV-SCH-007), online or in the hall.
/// The kind of a class is Scheduling's fact and Booking cannot reference Scheduling, so the host answers (the same shape as <c>ISlotHidingGate</c>).
/// </summary>
public interface ISlotSeatRule
{
    Task<bool> IsOneSeatAsync(SlotId slotId, CancellationToken cancellationToken);
}

public static class SlotSeatRules
{
    /// <summary>The format the seat count and the seat check read: a hybrid class counts the hall only, unless it is one seat in all, and then every booking takes it.</summary>
    public static async Task<ClassFormat> SeatFormatAsync(this ISlotSeatRule? rule, SlotId slotId, ClassFormat format, CancellationToken cancellationToken) =>
        format == ClassFormat.Hybrid && rule is not null && await rule.IsOneSeatAsync(slotId, cancellationToken).ConfigureAwait(false) ? ClassFormat.InPerson : format;
}
