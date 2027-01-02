// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Scheduling;

// #13667 / DEC-451, D52-X107 — the owner of a shared membership books a class for themself and for the children the membership holds. A child has no account,
// so the owner is the only one who can book or cancel for them.
public sealed record FamilyChild(Guid ClientId, string Name, Guid? BookingId);

/// <param name="Visits">The visits left after the earlier classes already booked on the membership; meaningless when <paramref name="Unlimited"/>.</param>
/// <param name="Total">What the membership was issued with.</param>
/// <param name="OwnDrawsHere">The viewer's own booking of this class draws on this membership, so it is counted in «Лишиться».</param>
/// <param name="CanBook">The class still takes bookings (open and not begun), so a child not on it has «Записатися».</param>
/// <param name="Here">The bookings of this membership that stand on this class, whoever holds them (another adult member too); each takes a visit.</param>
public sealed record FamilyBooking(string PlanName, int Visits, int Total, bool Unlimited, bool OwnDrawsHere, IReadOnlyList<FamilyChild> Children, bool CanBook = false, int Here = 0);

public interface IFamilyBookingClient
{
    /// <summary>Null when the viewer owns no membership with a child that can pay for this class (the flag off, too).</summary>
    Task<FamilyBooking?> GetAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken);

    /// <summary>Books each named child; the ids that are not the viewer's children are ignored. Returns how many were booked.</summary>
    Task<int> BookAsync(Guid slotId, PlatformActorId actor, IReadOnlyCollection<Guid> childClientIds, CancellationToken cancellationToken);

    /// <summary>Cancels a child's booking of this class; <see cref="CancelOutcome.Failed"/> when the booking is not one of the viewer's children's.</summary>
    Task<CancelOutcome> CancelAsync(Guid slotId, PlatformActorId actor, Guid bookingId, CancellationToken cancellationToken);
}
