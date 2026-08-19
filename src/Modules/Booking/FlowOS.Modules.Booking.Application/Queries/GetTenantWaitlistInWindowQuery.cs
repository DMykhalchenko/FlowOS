// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Booking.Application.Queries;

// The read behind the «Черга» feed cell (#2517, epic #2473): every waitlist entry joined in [From, To],
// ANY status, across all clients and all slots — the question the retired /admin/bookings/waitlist screen
// could not ask at all ("who is waiting, and for what?"), because it could only look up ONE entry you
// already knew the client and the slot of. Status is not filtered: it is what places the row on the axis
// (queued above «зараз», promoted/removed below).
public sealed record GetTenantWaitlistInWindowQuery(TenantId TenantId, DateTimeOffset From, DateTimeOffset To);

public sealed class GetTenantWaitlistInWindowQueryHandler
{
    private readonly IWaitlistRepository _repository;

    public GetTenantWaitlistInWindowQueryHandler(IWaitlistRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<WaitlistDto>> HandleAsync(
        GetTenantWaitlistInWindowQuery query, CancellationToken cancellationToken)
    {
        var entries = await _repository
            .GetInWindowAsync(query.TenantId, query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

        return entries.Select(WaitlistDto.From).ToList();
    }
}
