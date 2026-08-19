// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

public sealed record LeaveWaitlistCommand(TenantId TenantId, WaitlistEntryId EntryId);

public sealed class LeaveWaitlistHandler
{
    private readonly IWaitlistRepository _waitlist;

    public LeaveWaitlistHandler(IWaitlistRepository waitlist) => _waitlist = waitlist;

    public async Task HandleAsync(LeaveWaitlistCommand command, CancellationToken cancellationToken)
    {
        var entry = await _waitlist
            .FindAsync(command.EntryId, command.TenantId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("booking.waitlist_entry_not_found");

        entry.Remove("client_requested");

        await _waitlist.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
