// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

public sealed record LeaveWaitlistCommand(TenantId TenantId, WaitlistEntryId EntryId);

public sealed class LeaveWaitlistHandler
{
    private readonly IWaitlistRepository _waitlist;
    private readonly TimeProvider _clock;

    public LeaveWaitlistHandler(IWaitlistRepository waitlist, TimeProvider? clock = null)
    {
        _waitlist = waitlist;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(LeaveWaitlistCommand command, CancellationToken cancellationToken)
    {
        var entry = await _waitlist
            .FindAsync(command.EntryId, command.TenantId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("booking.waitlist_entry_not_found");

        entry.Remove("client_requested", _clock.GetUtcNow());

        await _waitlist.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
