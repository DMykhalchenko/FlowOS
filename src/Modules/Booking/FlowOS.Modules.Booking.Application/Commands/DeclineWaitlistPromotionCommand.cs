// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

// #7322 — the promoted client refuses the held seat. Like ExpireWaitlistPromotionsCommand it does NOT offer
// the seat onward (that needs the slot's capacity from Scheduling, composed in the Web layer); it returns the
// freed seat so the caller can.
public sealed record DeclineWaitlistPromotionCommand(TenantId TenantId, WaitlistEntryId EntryId, DateTimeOffset Now);

public sealed class DeclineWaitlistPromotionHandler
{
    private readonly IWaitlistRepository _waitlist;

    public DeclineWaitlistPromotionHandler(IWaitlistRepository waitlist) => _waitlist = waitlist;

    public async Task<FreedSeat> HandleAsync(DeclineWaitlistPromotionCommand command, CancellationToken cancellationToken)
    {
        var entry = await _waitlist
            .FindAsync(command.EntryId, command.TenantId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("booking.waitlist_entry_not_found");

        var seat = entry.DeclinePromotion(command.Now);

        await _waitlist.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new FreedSeat(entry.TenantId, entry.SlotId, seat, entry.Id);
    }
}
