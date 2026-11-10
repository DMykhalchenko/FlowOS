// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Hiding;

/// <summary>
/// #10012, DEC-139 — whether the class of a slot belongs to a person who is hidden EVERYWHERE (a locked account). The lists and pages already leave such a class out; this is the same answer asked at the
/// write, so a stale page, a saved link or a direct API call cannot book it either. Booking cannot reference Scheduling or Platform, so the host answers (the same shape as <c>IMembershipValidationPort</c>).
/// </summary>
/// <remarks>
/// A slot the host cannot find is NOT hidden here — the caller's own «slot not found» is that answer. While the hiding projection is not seeded the answer is «not hidden»: the public reads fail closed
/// (item 8), and a write that failed closed would stop every booking, and every seed, from the first start of a deploy until the replay finishes.
/// </remarks>
public interface ISlotHidingGate
{
    Task<bool> IsHiddenAsync(SlotId slotId, CancellationToken cancellationToken);
}
