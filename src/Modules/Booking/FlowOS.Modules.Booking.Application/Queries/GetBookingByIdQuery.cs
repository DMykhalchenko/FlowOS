// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Queries;

public sealed record GetBookingByIdQuery(TenantId TenantId, BookingId BookingId);

public sealed class GetBookingByIdQueryHandler
{
    private readonly IBookingRepository _repository;

    public GetBookingByIdQueryHandler(IBookingRepository repository)
        => _repository = repository;

    public async Task<BookingDto?> HandleAsync(GetBookingByIdQuery query, CancellationToken cancellationToken)
    {
        var booking = await _repository
            .FindAsync(query.BookingId, query.TenantId, cancellationToken)
            .ConfigureAwait(false);

        return booking is null ? null : BookingDto.From(booking);
    }
}
