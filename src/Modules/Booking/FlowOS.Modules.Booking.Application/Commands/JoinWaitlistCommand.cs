using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

public sealed record JoinWaitlistCommand(
    TenantId TenantId,
    ClientId ClientId,
    SlotId SlotId,
    int SlotCapacity);

public sealed class JoinWaitlistHandler
{
    private readonly IWaitlistRepository _waitlist;
    private readonly IBookingRepository _bookings;

    public JoinWaitlistHandler(IWaitlistRepository waitlist, IBookingRepository bookings)
    {
        _waitlist = waitlist;
        _bookings = bookings;
    }

    public async Task<WaitlistDto> HandleAsync(JoinWaitlistCommand command, CancellationToken cancellationToken)
    {
        var confirmedCount = await _bookings
            .CountConfirmedForSlotAsync(command.TenantId, command.SlotId, cancellationToken)
            .ConfigureAwait(false);

        var slotAtCapacity = confirmedCount >= command.SlotCapacity;

        var duplicate = await _waitlist
            .FindQueuedAsync(command.TenantId, command.ClientId, command.SlotId, cancellationToken)
            .ConfigureAwait(false);

        var nextPosition = await _waitlist
            .GetNextPositionAsync(command.TenantId, command.SlotId, cancellationToken)
            .ConfigureAwait(false);

        var entry = WaitlistEntry.Join(
            command.TenantId, command.ClientId, command.SlotId,
            slotAtCapacity, duplicate is not null, nextPosition);

        await _waitlist.AddAsync(entry, cancellationToken).ConfigureAwait(false);
        await _waitlist.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return WaitlistDto.From(entry);
    }
}
