using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;

namespace FlowOS.Tests.Component;

// #9210 — an unpaid booking's item closes by the clock once its class is over, whether or not the payment mode gave it a deadline.
public sealed class PaymentAwaitingPastClassSweeperTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    private sealed class Slots(Dictionary<BookingId, Guid> slotOf, Dictionary<ScheduleSlotId, DateTimeOffset> ends) : IBookingSlotLookup, IScheduleSlotEndLookup
    {
        public Task<IReadOnlyDictionary<BookingId, Guid>> GetSlotIdsAsync(IReadOnlyCollection<BookingId> ids, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<BookingId, Guid>>(slotOf);

        public Task<IReadOnlyDictionary<ScheduleSlotId, DateTimeOffset>> GetEndsAsync(IReadOnlyCollection<ScheduleSlotId> ids, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<ScheduleSlotId, DateTimeOffset>>(ends);
    }

    private static ActionItem Unpaid(Guid bookingId, ActionItemType type = ActionItemType.PaymentAwaiting) =>
        ActionItem.Create(
            null, RecipientRef.ForActor(Guid.NewGuid()), type, ActionItemSubjectKind.Booking, bookingId,
            visibleFromUtc: Now.AddDays(-2), now: Now.AddDays(-2), deadlineUtc: null);

    private static async Task<(NotificationsDbContext Db, int Closed)> SweepAsync(IEnumerable<ActionItem> seed, Dictionary<BookingId, Guid> slotOf, Dictionary<ScheduleSlotId, DateTimeOffset> ends)
    {
        var db = new NotificationsDbContext(new DbContextOptionsBuilder<NotificationsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.ActionItems.AddRange(seed);
        await db.SaveChangesAsync();

        var repository = new ActionItemRepository(db);
        var lookups = new Slots(slotOf, ends);
        var sweeper = new PaymentAwaitingPastClassSweeper(repository, lookups, lookups, new ResolveActionItemsHandler(repository), NullLogger<PaymentAwaitingPastClassSweeper>.Instance);
        return (db, await sweeper.SweepAsync(Now, CancellationToken.None));
    }

    [Fact]
    public async Task AnItemOfAClassThatIsOver_ClosesAsExpired_AndAnItemOfAClassStillToCome_StaysOpen()
    {
        var (pastBooking, futureBooking) = (Guid.NewGuid(), Guid.NewGuid());
        var (pastSlot, futureSlot) = (Guid.NewGuid(), Guid.NewGuid());
        var past = Unpaid(pastBooking);
        var future = Unpaid(futureBooking);

        var (db, closed) = await SweepAsync(
            [past, future],
            new() { [new BookingId(pastBooking)] = pastSlot, [new BookingId(futureBooking)] = futureSlot },
            new() { [new ScheduleSlotId(pastSlot)] = Now.AddHours(-1), [new ScheduleSlotId(futureSlot)] = Now.AddHours(1) });

        Assert.Equal(1, closed);
        Assert.Equal(ActionItemStatus.Expired, (await db.ActionItems.AsNoTracking().SingleAsync(i => i.Id == past.Id)).Status);
        Assert.True((await db.ActionItems.AsNoTracking().SingleAsync(i => i.Id == future.Id)).IsOpen);
    }

    [Fact]
    public async Task AClassEndingExactlyNow_IsOver()
    {
        var booking = Guid.NewGuid();
        var slot = Guid.NewGuid();
        var (_, closed) = await SweepAsync([Unpaid(booking)], new() { [new BookingId(booking)] = slot }, new() { [new ScheduleSlotId(slot)] = Now });

        Assert.Equal(1, closed);
    }

    [Fact]
    public async Task AnItemWhoseBookingLeadsToNoClass_IsLeftAlone_AndOtherTypesAreNotTouched()
    {
        var orphan = Unpaid(Guid.NewGuid());
        var otherBooking = Guid.NewGuid();
        var otherSlot = Guid.NewGuid();
        var other = Unpaid(otherBooking, ActionItemType.RefundOwed);

        var (db, closed) = await SweepAsync(
            [orphan, other], new() { [new BookingId(otherBooking)] = otherSlot }, new() { [new ScheduleSlotId(otherSlot)] = Now.AddDays(-1) });

        Assert.Equal(0, closed);
        Assert.True((await db.ActionItems.AsNoTracking().SingleAsync(i => i.Id == orphan.Id)).IsOpen);
        Assert.True((await db.ActionItems.AsNoTracking().SingleAsync(i => i.Id == other.Id)).IsOpen);
    }
}
