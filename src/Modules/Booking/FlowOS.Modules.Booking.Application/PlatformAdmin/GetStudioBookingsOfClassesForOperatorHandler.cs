// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.PlatformAdmin;

/// <param name="SlotIds">The classes the caller already scoped to one space (Booking cannot see class time, so Scheduling picks them).</param>
public sealed record GetStudioBookingsOfClassesForOperatorQuery(OperatorContext Operator, IReadOnlyCollection<Guid> SlotIds);

/// <summary>A number and nothing else: the type has no member that could carry a person (D34-S2, INV-PRIV-003).</summary>
public sealed record StudioClassBookings(int Bookings);

/// <summary>
/// How many bookings of the given classes are not cancelled (status Confirmed), for the operator's studio card (#7554, D34-S2: «записи
/// на тиждень — не скасовано, вирішує власник»). Writes no audit entry of its own — it is composed into the studio detail, whose opening
/// the Platform module has already recorded.
/// </summary>
public sealed class GetStudioBookingsOfClassesForOperatorHandler
{
    private readonly IBookingRepository _bookings;

    public GetStudioBookingsOfClassesForOperatorHandler(IBookingRepository bookings) => _bookings = bookings;

    public async Task<StudioClassBookings> HandleAsync(GetStudioBookingsOfClassesForOperatorQuery query, CancellationToken cancellationToken)
    {
        if (query.SlotIds.Count == 0)
            return new StudioClassBookings(0);

        var counts = await _bookings.CountConfirmedForSlotsAsync(query.SlotIds.Select(id => new SlotId(id)).ToList(), cancellationToken).ConfigureAwait(false);
        return new StudioClassBookings(counts.Values.Sum());
    }
}
