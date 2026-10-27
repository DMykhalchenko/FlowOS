using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Application;

// #6311 — the teacher cancels a participant's booking on a venue-less class. Nothing here is keyed by a
// tenant; the booking is found through its slot and the authority is the slot's owner.
public sealed class CancelVenuelessBookingHandlerTests
{
    private static readonly DateTimeOffset ClassStart = DateTimeOffset.UtcNow.AddDays(3);

    private static async Task<(FakeBookingRepository Repo, BookingAggregate Booking, PlatformActorId Owner)> ASeededBookingAsync()
    {
        var repo = new FakeBookingRepository();
        var booking = BookingAggregate.CreateForVenuelessEvent(PlatformActorId.New(), SlotId.New(),
            bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: ClassStart, nowUtc: DateTimeOffset.UtcNow);
        await repo.AddAsync(booking, CancellationToken.None);
        return (repo, booking, PlatformActorId.New());
    }

    private static CancelVenuelessBookingCommand Command(
        BookingAggregate booking, PlatformActorId acting, PlatformActorId? owner, TimeSpan? window = null) =>
        new(acting, booking.Id, booking.SlotId, owner, ClassStart, window ?? TimeSpan.FromHours(4), "slot_owner_cancelled");

    [Fact]
    public async Task TheSlotOwner_CancelsTheBooking_WithoutAnyTenant()
    {
        var (repo, booking, owner) = await ASeededBookingAsync();

        await new CancelVenuelessBookingHandler(repo)
            .HandleAsync(Command(booking, owner, owner), CancellationToken.None);

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
    }

    // The isolation test the issue asks for: a teacher must never cancel a booking on a class they do not own.
    [Fact]
    public async Task SomeoneWhoDoesNotOwnTheSlot_IsRefused_AndTheBookingIsUntouched()
    {
        var (repo, booking, owner) = await ASeededBookingAsync();
        var intruder = PlatformActorId.New();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new CancelVenuelessBookingHandler(repo)
            .HandleAsync(Command(booking, intruder, owner), CancellationToken.None));

        Assert.Equal("booking.cancel_not_slot_owner", ex.Message);
        Assert.NotEqual(BookingStatus.Cancelled, booking.Status);
    }

    // A booking id that is not on THIS slot is "not found" — knowing an id is not a way to reach it.
    [Fact]
    public async Task ABookingOnAnotherSlot_IsNotFound()
    {
        var (repo, booking, owner) = await ASeededBookingAsync();
        var otherSlot = Command(booking, owner, owner) with { SlotId = SlotId.New() };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new CancelVenuelessBookingHandler(repo)
            .HandleAsync(otherSlot, CancellationToken.None));

        Assert.Equal("booking.not_found", ex.Message);
        Assert.NotEqual(BookingStatus.Cancelled, booking.Status);
    }

    [Fact]
    public async Task InsideTheTeachersWindow_IsRefused()
    {
        var (repo, booking, owner) = await ASeededBookingAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new CancelVenuelessBookingHandler(repo)
            .HandleAsync(Command(booking, owner, owner, window: TimeSpan.FromDays(10)), CancellationToken.None));

        Assert.Equal("booking.cancellation_window_expired", ex.Message);
    }

    // DEC-274 item 2 (#7474): the venue-less path gets the same rule with the owner's window.
    [Fact]
    public async Task InsideTheTeachersWindow_WhenAfterTheWindowIsAllowed_IsCancelledWithoutRefund()
    {
        var (repo, booking, owner) = await ASeededBookingAsync();

        await new CancelVenuelessBookingHandler(repo).HandleAsync(
            Command(booking, owner, owner, window: TimeSpan.FromDays(10)) with { AllowAfterWindowWithoutRefund = true },
            CancellationToken.None);

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.True(booking.DomainEvents.OfType<BookingCancelled>().Single().WithoutRefund);
    }
}
