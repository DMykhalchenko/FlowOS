// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Queries;

public sealed record GetClientWaitlistEntryQuery(TenantId TenantId, ClientId ClientId, SlotId SlotId);

public sealed class GetClientWaitlistEntryHandler
{
    private readonly IWaitlistRepository _waitlist;

    public GetClientWaitlistEntryHandler(IWaitlistRepository waitlist) => _waitlist = waitlist;

    public async Task<WaitlistDto?> HandleAsync(GetClientWaitlistEntryQuery query, CancellationToken cancellationToken)
    {
        var entry = await _waitlist
            .FindQueuedAsync(query.TenantId, query.ClientId, query.SlotId, cancellationToken)
            .ConfigureAwait(false);

        return entry is null ? null : WaitlistDto.From(entry);
    }
}
