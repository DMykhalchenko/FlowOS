// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

// #7322 — the promoted client takes the held seat.
public sealed record AcceptWaitlistPromotionCommand(TenantId TenantId, WaitlistEntryId EntryId, DateTimeOffset Now);

public sealed class AcceptWaitlistPromotionHandler
{
    private readonly IWaitlistRepository _waitlist;

    public AcceptWaitlistPromotionHandler(IWaitlistRepository waitlist) => _waitlist = waitlist;

    public async Task HandleAsync(AcceptWaitlistPromotionCommand command, CancellationToken cancellationToken)
    {
        var entry = await _waitlist
            .FindAsync(command.EntryId, command.TenantId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("booking.waitlist_entry_not_found");

        entry.AcceptPromotion(command.Now);

        await _waitlist.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
