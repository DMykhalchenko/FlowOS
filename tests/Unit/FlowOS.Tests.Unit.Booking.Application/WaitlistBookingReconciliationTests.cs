using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Application;

// #8667 / AUD-BOOK-002 (b) — a promotion holds no seat, so a queued client can book directly; the promotion
// skips them and the entry closes when the booking is confirmed.
public sealed class WaitlistBookingReconciliationTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly SlotId Slot = SlotId.New();

    // Fixed instants; the start is far ahead because the handlers compare it with the real clock themselves.
    private static readonly DateTimeOffset Start = new(2099, 1, 2, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = Start.AddDays(-1);

    [Fact]
    public async Task Promote_SkipsAQueuedClientWhoAlreadyHoldsABookingForTheSlot()
    {
        var alreadyBooked = ClientId.New();
        var waiting = ClientId.New();
        var first = QueuedEntry(alreadyBooked, position: 1);
        var second = QueuedEntry(waiting, position: 2);

        var bookings = new FakeBookingRepository();
        await bookings.AddAsync(ConfirmedBooking(alreadyBooked), CancellationToken.None);

        var promoted = await new PromoteFromWaitlistHandler(new Queue([first, second]), bookings).HandleAsync(
            new PromoteFromWaitlistCommand(Tenant, Slot, SlotCapacity: 5, Start, BookingId.New()),
            CancellationToken.None);

        Assert.NotNull(promoted);
        Assert.Equal(waiting.Value, promoted.ClientId);
    }

    [Fact]
    public async Task Promote_WhenEveryQueuedClientHoldsABooking_OffersTheSeatToNobody()
    {
        var holder = ClientId.New();
        var entry = QueuedEntry(holder, position: 1);
        var bookings = new FakeBookingRepository();
        await bookings.AddAsync(ConfirmedBooking(holder), CancellationToken.None);

        var promoted = await new PromoteFromWaitlistHandler(new Queue([entry]), bookings).HandleAsync(
            new PromoteFromWaitlistCommand(Tenant, Slot, SlotCapacity: 5, Start, BookingId.New()),
            CancellationToken.None);

        Assert.Null(promoted);
        Assert.Equal(WaitlistStatus.Queued, entry.Status);
    }

    [Fact]
    public async Task CloseOnBooking_RemovesTheQueuedEntryOfThatClientOnly()
    {
        var booked = ClientId.New();
        var other = ClientId.New();
        var bookedEntry = QueuedEntry(booked, position: 1);
        var otherEntry = QueuedEntry(other, position: 2);
        var queue = new Queue([bookedEntry, otherEntry]);

        var closed = await new CloseQueuedEntryOnBookingHandler(queue, new FixedClock(Now))
            .HandleAsync(new CloseQueuedEntryOnBookingCommand(Tenant, booked, Slot), CancellationToken.None);

        Assert.True(closed);
        Assert.Equal(WaitlistStatus.Removed, bookedEntry.Status);
        Assert.Equal(CloseQueuedEntryOnBookingHandler.BookedDirectlyReasonCode, bookedEntry.RemovalReasonCode);
        Assert.Equal(Now, bookedEntry.RemovedAtUtc);
        Assert.Equal(WaitlistStatus.Queued, otherEntry.Status);
    }

    [Fact]
    public async Task CloseOnBooking_ForAClientWhoIsNotQueued_IsANoOp()
    {
        var queue = new Queue([QueuedEntry(ClientId.New(), position: 1)]);

        var closed = await new CloseQueuedEntryOnBookingHandler(queue, new FixedClock(Now))
            .HandleAsync(new CloseQueuedEntryOnBookingCommand(Tenant, ClientId.New(), Slot), CancellationToken.None);

        Assert.False(closed);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static BookingAggregate ConfirmedBooking(ClientId client)
    {
        var booking = BookingAggregate.Create(
            Tenant, client, Slot, tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: Start, nowUtc: Now);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, nowUtc: Now);
        return booking;
    }

    private static WaitlistEntry QueuedEntry(ClientId client, int position) => WaitlistEntry.Join(
        Tenant, client, Slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false,
        slotStatusIsBookingOpen: true, nextPosition: position, slotStartUtc: Start,
        nowUtc: Now, bookerHasActiveBooking: false);

    // Only what the two handlers call is implemented; the rest throws so a handler that starts calling
    // something new fails loudly instead of passing against an invented answer.
    private sealed class Queue(List<WaitlistEntry> entries) : IWaitlistRepository
    {
        public Task<WaitlistEntry?> FindQueuedAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken ct)
            => Task.FromResult(entries.FirstOrDefault(e => e.ClientId == clientId && e.Status == WaitlistStatus.Queued));

        public Task<int> GetNextPositionAsync(TenantId tenantId, SlotId slotId, CancellationToken ct)
            => Task.FromResult(entries.Count + 1);

        public Task AddAsync(WaitlistEntry entry, CancellationToken ct)
        {
            entries.Add(entry);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;

        public Task<IReadOnlyList<WaitlistEntry>> GetQueuedBySlotAsync(TenantId tenantId, SlotId slotId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<WaitlistEntry>>(
                entries.Where(e => e.Status == WaitlistStatus.Queued).OrderBy(e => e.Position).ToList());

        public Task<WaitlistEntry?> FindPromotedForBookingAsync(TenantId tenantId, BookingId cancelledBookingId, CancellationToken ct)
            => Task.FromResult(entries.FirstOrDefault(e => e.PromotedForBookingId == cancelledBookingId));

        public Task<bool> TrySavePromotionAsync(WaitlistEntry entry, CancellationToken ct) => Task.FromResult(true);

        public Task<WaitlistEntry?> FindAsync(WaitlistEntryId id, TenantId tenantId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<WaitlistEntry>> GetExpiredPromotionsAsync(DateTimeOffset now, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<WaitlistEntry>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<WaitlistEntry>> GetBySlotIdsAsync(IReadOnlyCollection<SlotId> slotIds, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<WaitlistEntry>> GetQueuedByClientsAcrossTenantsAsync(IReadOnlyCollection<ClientId> clientIds, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<int> CountQueuedForSlotAsync(TenantId tenantId, SlotId slotId, CancellationToken ct)
            => throw new NotSupportedException();
    }
}
