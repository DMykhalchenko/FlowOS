// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Queries;

public sealed record GetClientBookingCountsQuery(TenantId TenantId, ClientId ClientId);

public sealed record ClientBookingCounts(int Total, int Confirmed);

public sealed class GetClientBookingCountsQueryHandler
{
    private readonly IBookingRepository _repository;

    public GetClientBookingCountsQueryHandler(IBookingRepository repository) => _repository = repository;

    public async Task<ClientBookingCounts> HandleAsync(GetClientBookingCountsQuery query, CancellationToken cancellationToken)
    {
        var total = await _repository.CountByClientAsync(query.TenantId, query.ClientId, cancellationToken).ConfigureAwait(false);
        var confirmed = await _repository.CountConfirmedByClientAsync(query.TenantId, query.ClientId, cancellationToken).ConfigureAwait(false);
        return new ClientBookingCounts(total, confirmed);
    }
}
