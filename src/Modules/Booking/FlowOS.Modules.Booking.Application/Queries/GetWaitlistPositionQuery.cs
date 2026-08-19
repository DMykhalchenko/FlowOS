// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Queries;

public sealed record GetWaitlistPositionQuery(TenantId TenantId, WaitlistEntryId EntryId);

public sealed class GetWaitlistPositionHandler
{
    private readonly IWaitlistRepository _waitlist;

    public GetWaitlistPositionHandler(IWaitlistRepository waitlist) => _waitlist = waitlist;

    public async Task<WaitlistDto?> HandleAsync(GetWaitlistPositionQuery query, CancellationToken cancellationToken)
    {
        var entry = await _waitlist.FindAsync(query.EntryId, query.TenantId, cancellationToken).ConfigureAwait(false);
        return entry is null ? null : WaitlistDto.From(entry);
    }
}
