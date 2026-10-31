using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Application;

// #7475 — a participant cancels their own booking on a class with no studio; the window is the owner's.
public sealed class CancelOwnVenuelessBookingHandlerTests
{
    private static readonly DateTimeOffset Now = new(2030, 6, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ClassStart = Now.AddHours(10);

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static async Task<(FakeBookingRepository Repo, BookingAggregate Booking)> ASeededBookingAsync()
    {
        var repo = new FakeBookingRepository();
        var booking = BookingAggregate.CreateForVenuelessEvent(PlatformActorId.New(), SlotId.New(),
            bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: ClassStart, nowUtc: Now);
        await repo.AddAsync(booking, CancellationToken.None);
        return (repo, booking);
    }

    private static CancelOwnVenuelessBookingCommand Command(BookingAggregate booking, TimeSpan window) =>
        new(booking.Id, booking.SlotId, ClassStart, window, "student_cancelled", AllowAfterWindowWithoutRefund: true);

    [Fact]
    public async Task InsideTheOwnersWindow_TheBookingIsCancelled_AndThePaymentIsReturned()
    {
        var (repo, booking) = await ASeededBookingAsync();

        var kept = await new CancelOwnVenuelessBookingHandler(repo, new FixedClock())
            .HandleAsync(Command(booking, TimeSpan.FromHours(2)), CancellationToken.None);

        Assert.False(kept);
        Assert.Equal(BookingStatus.Cancelled, booking.Status);
    }

    [Fact]
    public async Task AfterTheOwnersWindow_TheBookingIsCancelled_AndThePaymentIsKept()
    {
        var (repo, booking) = await ASeededBookingAsync();

        var kept = await new CancelOwnVenuelessBookingHandler(repo, new FixedClock())
            .HandleAsync(Command(booking, TimeSpan.FromHours(24)), CancellationToken.None);

        Assert.True(kept);
        Assert.Equal(BookingStatus.Cancelled, booking.Status);
    }

    [Fact]
    public async Task ABookingOnAnotherSlot_IsNotFound()
    {
        var (repo, booking) = await ASeededBookingAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new CancelOwnVenuelessBookingHandler(repo, new FixedClock())
            .HandleAsync(Command(booking, TimeSpan.FromHours(2)) with { SlotId = SlotId.New() }, CancellationToken.None));

        Assert.Equal("booking.not_found", ex.Message);
        Assert.NotEqual(BookingStatus.Cancelled, booking.Status);
    }
}
