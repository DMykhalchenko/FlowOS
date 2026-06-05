using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

public sealed record PromoteFromWaitlistCommand(TenantId TenantId, SlotId SlotId, int SlotCapacity);

// Walks the queue in position order, skipping entries whose membership is expired/frozen.
// Returns the promoted entry dto, or null when the queue is empty or all entries were skipped.
public sealed class PromoteFromWaitlistHandler
{
    private readonly IWaitlistRepository _waitlist;
    private readonly IBookingRepository _bookings;
    private readonly IMembershipValidationPort? _membershipValidation;

    public PromoteFromWaitlistHandler(
        IWaitlistRepository waitlist,
        IBookingRepository bookings,
        IMembershipValidationPort? membershipValidation = null)
    {
        _waitlist = waitlist;
        _bookings = bookings;
        _membershipValidation = membershipValidation;
    }

    public async Task<WaitlistDto?> HandleAsync(PromoteFromWaitlistCommand command, CancellationToken cancellationToken)
    {
        var confirmedCount = await _bookings
            .CountConfirmedForSlotAsync(command.TenantId, command.SlotId, cancellationToken)
            .ConfigureAwait(false);

        if (confirmedCount >= command.SlotCapacity)
            return null;

        var queue = await _waitlist
            .GetQueuedBySlotAsync(command.TenantId, command.SlotId, cancellationToken)
            .ConfigureAwait(false);

        foreach (var entry in queue)
        {
            var membershipValid = _membershipValidation is null
                || await _membershipValidation.IsMembershipValidAsync(command.TenantId, entry.ClientId.Value, cancellationToken)
                    .ConfigureAwait(false);

            if (entry.TryPromote(membershipValid))
            {
                await _waitlist.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return WaitlistDto.From(entry);
            }
        }

        return null;
    }
}
