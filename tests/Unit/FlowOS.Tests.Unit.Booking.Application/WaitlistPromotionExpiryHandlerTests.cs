using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Application;

// #2602 — the two things the application layer must get right, and neither is about expiring anything.
//
//   1. The freed seat must be handed to the NEXT person, not back to the one who just let it lapse — or the
//      job would re-offer it to them every two hours, forever, and the queue behind them would never move.
//   2. The lapsed entry must have RELEASED its (TenantId, PromotedForBookingId) key before that happens, or
//      the unique index (#2575) would refuse the new promotion for the same seat.
public sealed class WaitlistPromotionExpiryHandlerTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly SlotId Slot = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero);
    private static readonly BookingId FreedSeat = new(Guid.NewGuid());
    [Fact]
    public async Task Expiring_ReturnsTheFreedSeat_AndReleasesItsKey()
    {
        var lapsed = Entry(position: 1);
        lapsed.TryPromote(membershipValid: true, FreedSeat, Now.AddDays(1), Now);

        var repo = new FakeWaitlist([lapsed]);
        var handler = new ExpireWaitlistPromotionsHandler(repo);

        var freed = await handler.HandleAsync(
            new ExpireWaitlistPromotionsCommand(lapsed.PromotionExpiresAtUtc!.Value), CancellationToken.None);

        var seat = Assert.Single(freed);
        Assert.Equal(FreedSeat, seat.CancelledBookingId);
        Assert.Equal(lapsed.Id, seat.LapsedEntryId);
        Assert.Null(lapsed.PromotedForBookingId);          // the key is free for the next promotion
        Assert.Equal(WaitlistStatus.Queued, lapsed.Status);
        Assert.True(repo.Saved);                            // saved BEFORE anyone else is promoted
    }

    [Fact]
    public async Task ALiveOffer_IsNotExpired()
    {
        var live = Entry(position: 1);
        live.TryPromote(membershipValid: true, FreedSeat, Now.AddDays(1), Now);

        var handler = new ExpireWaitlistPromotionsHandler(new FakeWaitlist([live]));

        var freed = await handler.HandleAsync(
            new ExpireWaitlistPromotionsCommand(live.PromotionExpiresAtUtc!.Value.AddMinutes(-1)),
            CancellationToken.None);

        Assert.Empty(freed);
        Assert.Equal(WaitlistStatus.Promoted, live.Status);
    }

    // THE LOOP GUARD. The lapsed person is back in the queue at position 1 — so a naive re-offer walks the
    // queue in position order and hands them the very seat they just let go. Every two hours. Forever.
    [Fact]
    public async Task TheFreedSeat_GoesToTheNextPerson_NotBackToTheOneWhoLetItLapse()
    {
        var lapsed = Entry(position: 1);
        lapsed.TryPromote(membershipValid: true, FreedSeat, Now.AddDays(1), Now);
        lapsed.ExpirePromotion(lapsed.PromotionExpiresAtUtc!.Value);   // back in the queue, position 1

        var next = Entry(position: 2);

        var repo = new FakeWaitlist([lapsed, next]);
        var promote = new PromoteFromWaitlistHandler(repo, new FakeBookingRepository(), clock: new FixedClock(Now));

        var result = await promote.HandleAsync(
            new PromoteFromWaitlistCommand(Tenant, Slot, SlotCapacity: 1, Now.AddDays(1), FreedSeat, ExcludeEntryId: lapsed.Id),
            CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(next.ClientId.Value, result!.ClientId);
        Assert.Equal(WaitlistStatus.Promoted, next.Status);
        Assert.Equal(WaitlistStatus.Queued, lapsed.Status);   // still waiting — for the NEXT seat, not this one
    }

    // #7676 — a class that has begun has no seat to offer: nobody is promoted and nobody is marked.
    [Fact]
    public async Task AClassThatHasBegun_PromotesNobody()
    {
        var waiting = Entry(position: 1);
        var repo = new FakeWaitlist([waiting]);
        var promote = new PromoteFromWaitlistHandler(repo, new FakeBookingRepository(), clock: new FixedClock(Now));

        var result = await promote.HandleAsync(
            new PromoteFromWaitlistCommand(Tenant, Slot, SlotCapacity: 1, Now.AddMinutes(-5), FreedSeat),
            CancellationToken.None);

        Assert.Null(result);
        Assert.Equal(WaitlistStatus.Queued, waiting.Status);
        Assert.False(repo.Saved);
    }

    // #7676 — the offer for a class in 40 minutes is held 30 minutes, not two hours, and the expiry then hands
    // the seat on (the existing expiry handler is unchanged: it reads PromotionExpiresAtUtc).
    [Fact]
    public async Task ForAClassInFortyMinutes_TheOfferIsHeldThirtyMinutes()
    {
        var waiting = Entry(position: 1);
        var repo = new FakeWaitlist([waiting]);
        var promote = new PromoteFromWaitlistHandler(repo, new FakeBookingRepository(), clock: new FixedClock(Now));
        var before = Now;

        await promote.HandleAsync(
            new PromoteFromWaitlistCommand(Tenant, Slot, SlotCapacity: 1, before.AddMinutes(40), FreedSeat),
            CancellationToken.None);

        var held = waiting.PromotionExpiresAtUtc!.Value - waiting.PromotedAtUtc!.Value;
        Assert.Equal(TimeSpan.FromMinutes(30), held);
    }

    // #7322 — the resolution handlers persist, and declining hands back the freed seat for re-offer.
    [Fact]
    public async Task Accepting_SavesTheEntryAsAccepted()
    {
        var entry = Entry(position: 1);
        entry.TryPromote(membershipValid: true, FreedSeat, Now.AddDays(1), Now);
        var repo = new FakeWaitlist([entry]);

        await new AcceptWaitlistPromotionHandler(repo).HandleAsync(
            new AcceptWaitlistPromotionCommand(Tenant, entry.Id, Now), CancellationToken.None);

        Assert.Equal(WaitlistStatus.Accepted, entry.Status);
        Assert.True(repo.Saved);
    }

    [Fact]
    public async Task Declining_ReturnsTheFreedSeat_AndReleasesItsKeyBeforeSaving()
    {
        var entry = Entry(position: 1);
        entry.TryPromote(membershipValid: true, FreedSeat, Now.AddDays(1), Now);
        var repo = new FakeWaitlist([entry]);

        var seat = await new DeclineWaitlistPromotionHandler(repo).HandleAsync(
            new DeclineWaitlistPromotionCommand(Tenant, entry.Id, Now), CancellationToken.None);

        Assert.Equal(FreedSeat, seat.CancelledBookingId);
        Assert.Equal(entry.Id, seat.LapsedEntryId);
        Assert.Null(entry.PromotedForBookingId);
        Assert.Equal(WaitlistStatus.Removed, entry.Status);
        Assert.True(repo.Saved);
    }

    [Fact]
    public async Task ResolvingAnUnknownEntry_IsRefused()
    {
        var repo = new FakeWaitlist([]);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new AcceptWaitlistPromotionHandler(repo).HandleAsync(
                new AcceptWaitlistPromotionCommand(Tenant, WaitlistEntryId.New(), Now), CancellationToken.None));

        Assert.Equal("booking.waitlist_entry_not_found", ex.Message);
        Assert.False(repo.Saved);
    }

    private static WaitlistEntry Entry(int position) => WaitlistEntry.Join(
        Tenant, new ClientId(Guid.NewGuid()), Slot,
        bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: position, slotStartUtc: Now.AddHours(1), nowUtc: Now, bookerHasActiveBooking: false);

    private sealed class FakeWaitlist : IWaitlistRepository
    {

        private readonly List<WaitlistEntry> _entries;

        public FakeWaitlist(List<WaitlistEntry> entries) => _entries = entries;

        public bool Saved { get; private set; }

        public Task<IReadOnlyList<WaitlistEntry>> GetExpiredPromotionsAsync(DateTimeOffset now, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<WaitlistEntry>>(_entries.Where(e => e.IsPromotionExpired(now)).ToList());

        public Task<IReadOnlyList<WaitlistEntry>> GetQueuedBySlotAsync(TenantId tenantId, SlotId slotId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<WaitlistEntry>>(
                _entries.Where(e => e.Status == WaitlistStatus.Queued).OrderBy(e => e.Position).ToList());

        public Task<WaitlistEntry?> FindPromotedForBookingAsync(TenantId tenantId, BookingId cancelledBookingId, CancellationToken ct)
            => Task.FromResult(_entries.FirstOrDefault(e => e.PromotedForBookingId == cancelledBookingId));

        public Task<bool> TrySavePromotionAsync(WaitlistEntry entry, CancellationToken ct)
        {
            Saved = true;
            return Task.FromResult(true);
        }

        public Task SaveChangesAsync(CancellationToken ct)
        {
            Saved = true;
            return Task.CompletedTask;
        }

        public Task<WaitlistEntry?> FindAsync(WaitlistEntryId id, TenantId tenantId, CancellationToken ct)
            => Task.FromResult(_entries.FirstOrDefault(e => e.Id == id));

        public Task<WaitlistEntry?> FindQueuedAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<WaitlistEntry>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<WaitlistEntry>> GetBySlotIdsAsync(IReadOnlyCollection<SlotId> slotIds, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<WaitlistEntry>> GetQueuedByClientsAcrossTenantsAsync(IReadOnlyCollection<ClientId> clientIds, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<int> CountQueuedForSlotAsync(TenantId tenantId, SlotId slotId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<int> GetNextPositionAsync(TenantId tenantId, SlotId slotId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task AddAsync(WaitlistEntry entry, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
