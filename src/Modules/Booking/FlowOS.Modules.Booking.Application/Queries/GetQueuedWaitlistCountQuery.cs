// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Booking.Application.Queries;

// The number on the «Черга» ring cell (#5942, owner ruling 2026-09-20): how many people are still
// QUEUED in this studio — someone waiting on it to promote or notify them. It is deliberately not the
// size of the cell: promoted and removed entries are settled, and a badge that counted them would grow
// monotonically and stop meaning anything, which is why #3995 declined the raw group size.
//
// A separate read from GetTenantWaitlistInWindowQuery rather than a filter over it: the cell's content
// is fetched lazily on selection, and deriving the count from that load would make the ring pay for
// every cell's rows on every render.
public sealed record GetQueuedWaitlistCountQuery(TenantId TenantId);

public sealed class GetQueuedWaitlistCountQueryHandler
{
    private readonly IWaitlistRepository _repository;

    public GetQueuedWaitlistCountQueryHandler(IWaitlistRepository repository) => _repository = repository;

    public Task<int> HandleAsync(GetQueuedWaitlistCountQuery query, CancellationToken cancellationToken)
        => _repository.CountQueuedAsync(query.TenantId, cancellationToken);
}
