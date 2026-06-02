using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Queries;

public sealed record GetClientBookingsQuery(TenantId TenantId, ClientId ClientId);

public sealed class GetClientBookingsQueryHandler
{
    private readonly IBookingRepository _repository;

    public GetClientBookingsQueryHandler(IBookingRepository repository)
        => _repository = repository;

    public async Task<IReadOnlyList<BookingDto>> HandleAsync(
        GetClientBookingsQuery query,
        CancellationToken cancellationToken)
    {
        var bookings = await _repository.GetByClientAsync(query.TenantId, query.ClientId, cancellationToken)
            .ConfigureAwait(false);
        return bookings.Select(BookingDto.From).ToList();
    }
}
