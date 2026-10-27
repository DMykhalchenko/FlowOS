using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Application;

// #8668 / AUD-BOOK-003 — a cancelled class closes its queue and withdraws a live offer, so the expiry sweep
// has nothing to hand to the next person.
public sealed class CloseWaitlistForCancelledSlotHandlerTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly SlotId Slot = new(Guid.NewGuid());
    private static readonly SlotId OtherSlot = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 10, 27, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ClosesQueuedAndPromotedEntries_OfTheCancelledSlotOnly()
    {
        var queued = Entry(Slot, position: 2);
        var promoted = Entry(Slot, position: 1);
        promoted.TryPromote(membershipValid: true, new BookingId(Guid.NewGuid()), Now.AddDays(1), Now);
        var elsewhere = Entry(OtherSlot, position: 1);
        var repo = new FakeWaitlist([queued, promoted, elsewhere]);

        var closed = await new CloseWaitlistForCancelledSlotHandler(repo)
            .HandleAsync(new CloseWaitlistForCancelledSlotCommand(Slot), CancellationToken.None);

        Assert.Equal(2, closed);
        Assert.All([queued, promoted], e =>
        {
            Assert.Equal(WaitlistStatus.Removed, e.Status);
            Assert.Equal(BookingCancellationReasons.ClassCancelled, e.RemovalReasonCode);
            Assert.Null(e.PromotionExpiresAtUtc);
            Assert.Null(e.PromotedForBookingId);
            Assert.Contains(e.DomainEvents, ev => ev is WaitlistEntryRemoved);
        });
        Assert.Equal(WaitlistStatus.Queued, elsewhere.Status);
        Assert.True(repo.Saved);
    }

    [Fact]
    public async Task ALapsedOfferOfTheClosedQueue_CannotBeExpiredBackIntoIt()
    {
        var promoted = Entry(Slot, position: 1);
        promoted.TryPromote(membershipValid: true, new BookingId(Guid.NewGuid()), Now.AddDays(1), Now);
        var expiresAt = promoted.PromotionExpiresAtUtc!.Value;
        var repo = new FakeWaitlist([promoted]);

        await new CloseWaitlistForCancelledSlotHandler(repo)
            .HandleAsync(new CloseWaitlistForCancelledSlotCommand(Slot), CancellationToken.None);
        var freed = await new ExpireWaitlistPromotionsHandler(repo)
            .HandleAsync(new ExpireWaitlistPromotionsCommand(expiresAt.AddMinutes(1)), CancellationToken.None);

        Assert.Empty(freed);
        Assert.Equal(WaitlistStatus.Removed, promoted.Status);
    }

    // The closing instant is the injected clock's, not the wall clock's (WallClockReadGuard, epic #8540).
    [Fact]
    public async Task StampsTheClosure_WithTheInjectedClock()
    {
        var queued = Entry(Slot, position: 1);
        var repo = new FakeWaitlist([queued]);

        await new CloseWaitlistForCancelledSlotHandler(repo, new FixedClock(Now))
            .HandleAsync(new CloseWaitlistForCancelledSlotCommand(Slot), CancellationToken.None);

        Assert.Equal(Now, queued.RemovedAtUtc);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public async Task ARedelivery_FindsNothingLive_AndSavesNothing()
    {
        var removed = Entry(Slot, position: 1);
        removed.Remove("left", Now);
        var repo = new FakeWaitlist([removed]);

        var closed = await new CloseWaitlistForCancelledSlotHandler(repo)
            .HandleAsync(new CloseWaitlistForCancelledSlotCommand(Slot), CancellationToken.None);

        Assert.Equal(0, closed);
        Assert.False(repo.Saved);
    }

    [Fact]
    public void AnAcceptedEntry_IsNotClosedByTheCancellation()
    {
        var entry = Entry(Slot, position: 1);
        entry.TryPromote(membershipValid: true, new BookingId(Guid.NewGuid()), Now.AddDays(1), Now);
        entry.AcceptPromotion(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => entry.CloseBecauseClassCancelled(Now));

        Assert.Equal("booking.invalid_waitlist_transition", ex.Message);
    }

    private static WaitlistEntry Entry(SlotId slot, int position) => WaitlistEntry.Join(
        Tenant, new ClientId(Guid.NewGuid()), slot,
        bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true,
        nextPosition: position, slotStartUtc: Now.AddDays(1), nowUtc: Now, bookerHasActiveBooking: false);

    private sealed class FakeWaitlist : IWaitlistRepository
    {
        private readonly List<WaitlistEntry> _entries;

        public FakeWaitlist(List<WaitlistEntry> entries) => _entries = entries;

        public bool Saved { get; private set; }

        public Task<IReadOnlyList<WaitlistEntry>> GetBySlotIdsAsync(IReadOnlyCollection<SlotId> slotIds, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<WaitlistEntry>>(_entries.Where(e => slotIds.Contains(e.SlotId)).ToList());

        public Task<IReadOnlyList<WaitlistEntry>> GetExpiredPromotionsAsync(DateTimeOffset now, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<WaitlistEntry>>(_entries.Where(e => e.IsPromotionExpired(now)).ToList());

        public Task SaveChangesAsync(CancellationToken ct)
        {
            Saved = true;
            return Task.CompletedTask;
        }

        public Task<WaitlistEntry?> FindAsync(WaitlistEntryId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<WaitlistEntry?> FindQueuedAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WaitlistEntry>> GetQueuedBySlotAsync(TenantId tenantId, SlotId slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<WaitlistEntry?> FindPromotedForBookingAsync(TenantId tenantId, BookingId cancelledBookingId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WaitlistEntry>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WaitlistEntry>> GetQueuedByClientsAcrossTenantsAsync(IReadOnlyCollection<ClientId> clientIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountQueuedForSlotAsync(TenantId tenantId, SlotId slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> GetNextPositionAsync(TenantId tenantId, SlotId slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(WaitlistEntry entry, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> TrySavePromotionAsync(WaitlistEntry entry, CancellationToken ct) => throw new NotSupportedException();
    }
}
