// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Booking.Application.Queries;

// The read behind the «Бронювання» feed cell (#2536, epic #2473): every booking of the tenant requested in
// [From, To], ANY status. The retired screen could show nothing until a client was picked; this answers the
// studio's actual question — who is booked into what.
public sealed record GetTenantBookingsInWindowQuery(TenantId TenantId, DateTimeOffset From, DateTimeOffset To);

public sealed class GetTenantBookingsInWindowQueryHandler
{
    private readonly IBookingRepository _repository;

    public GetTenantBookingsInWindowQueryHandler(IBookingRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<BookingDto>> HandleAsync(
        GetTenantBookingsInWindowQuery query, CancellationToken cancellationToken)
    {
        var bookings = await _repository
            .GetInWindowAsync(query.TenantId, query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

        return bookings.Select(BookingDto.From).ToList();
    }
}
