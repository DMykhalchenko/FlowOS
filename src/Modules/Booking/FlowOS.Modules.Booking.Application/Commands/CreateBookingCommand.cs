using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Modules.Booking.Application.Commands;

public sealed record CreateBookingCommand(
    TenantId TenantId,
    ClientId ClientId,
    SlotId SlotId,
    int SlotCapacity,
    bool TenantSuspended);

public sealed class CreateBookingHandler
{
    private readonly IBookingRepository _repository;

    public CreateBookingHandler(IBookingRepository repository)
        => _repository = repository;

    public async Task<BookingDto> HandleAsync(
        CreateBookingCommand command,
        CancellationToken cancellationToken)
    {
        var duplicateActive = await _repository.HasActiveBookingForSlotAsync(
            command.TenantId, command.ClientId, command.SlotId, cancellationToken).ConfigureAwait(false);

        var confirmedCount = await _repository.CountConfirmedForSlotAsync(
            command.TenantId, command.SlotId, cancellationToken).ConfigureAwait(false);

        var booking = BookingAggregate.Create(command.TenantId, command.ClientId, command.SlotId, command.TenantSuspended);
        booking.Confirm(command.SlotCapacity - confirmedCount, duplicateActive);

        await _repository.AddAsync(booking, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return BookingDto.From(booking);
    }
}
