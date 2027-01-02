// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Scheduling;

/// <summary>
/// #14101 (board EventMoveOwn) — a class a booking can be moved to. <paramref name="Booked"/> is null where the class hides its count;
/// <paramref name="PriceDifferenceKopecks"/> is what the new class costs over the booked one, 0 when the price is the same or the booking is on a membership.
/// </summary>
public sealed record BookingMoveTarget(
    Guid SlotId, string Title, DateTimeOffset StartUtc, string? HallName = null, bool IsOnline = false, int Capacity = 0, int? Booked = null, long PriceDifferenceKopecks = 0);
