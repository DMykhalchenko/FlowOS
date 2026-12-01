// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;

namespace FlowOS.Modules.Booking.Application.PlatformAdmin;

public sealed record GetStudiosLastBookingForOperatorQuery(OperatorContext Operator, IReadOnlyCollection<Guid> StudioIds);

/// <summary>A moment per space and nothing else: the type has no member that could carry a person (D34-S2, INV-PRIV-003).</summary>
public sealed record StudiosLastBooking(IReadOnlyDictionary<Guid, DateTimeOffset> LastRequestedAt);

/// <summary>
/// When each space on the operator's list last had a booking requested (#7555, D34-S1: «остання активність»). Writes no audit entry of its own — it
/// is composed into the studios list, whose search the Platform module has already recorded.
/// </summary>
public sealed class GetStudiosLastBookingForOperatorHandler
{
    private readonly IBookingRepository _bookings;

    public GetStudiosLastBookingForOperatorHandler(IBookingRepository bookings) => _bookings = bookings;

    public async Task<StudiosLastBooking> HandleAsync(GetStudiosLastBookingForOperatorQuery query, CancellationToken cancellationToken)
    {
        if (query.StudioIds.Count == 0)
            return new StudiosLastBooking(new Dictionary<Guid, DateTimeOffset>());

        var last = await _bookings.LastRequestedAtForTenantsAsync([.. query.StudioIds.Select(id => new TenantId(id))], cancellationToken).ConfigureAwait(false);
        return new StudiosLastBooking(last.ToDictionary(x => x.Key.Value, x => x.Value));
    }
}
