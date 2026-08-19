// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Queries;

public sealed record GetClientBookingsQuery(TenantId TenantId, ClientId ClientId, PageRequest Page);

public sealed class GetClientBookingsQueryHandler
{
    private readonly IBookingRepository _repository;

    public GetClientBookingsQueryHandler(IBookingRepository repository)
        => _repository = repository;

    public async Task<PagedResult<BookingDto>> HandleAsync(
        GetClientBookingsQuery query,
        CancellationToken cancellationToken)
    {
        var total = await _repository.CountByClientAsync(query.TenantId, query.ClientId, cancellationToken).ConfigureAwait(false);
        var bookings = await _repository.GetByClientAsync(query.TenantId, query.ClientId, query.Page.Skip, query.Page.PageSize, cancellationToken).ConfigureAwait(false);
        return PagedResult<BookingDto>.From(bookings.Select(BookingDto.From).ToList(), total, query.Page);
    }
}
