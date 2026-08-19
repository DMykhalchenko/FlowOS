// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Queries;

public sealed record GetSlotBookingsQuery(TenantId TenantId, SlotId SlotId);

public sealed class GetSlotBookingsQueryHandler
{
    private readonly IBookingRepository _repository;

    public GetSlotBookingsQueryHandler(IBookingRepository repository)
        => _repository = repository;

    public async Task<IReadOnlyList<BookingDto>> HandleAsync(
        GetSlotBookingsQuery query,
        CancellationToken cancellationToken)
    {
        var bookings = await _repository
            .GetBySlotAsync(query.TenantId, query.SlotId, cancellationToken)
            .ConfigureAwait(false);

        return bookings.Select(BookingDto.From).ToList();
    }
}
