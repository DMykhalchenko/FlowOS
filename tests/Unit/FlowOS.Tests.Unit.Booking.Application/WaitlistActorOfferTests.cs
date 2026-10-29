// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Application;

// DEC-282 (#8781) — what happens to an OFFER made to a practitioner's student (an actor under the hall's tenant): accepting it is booking the seat,
// declining it or letting it lapse frees the seat for the next. Each path is run on a real aggregate with a real transition; the repository is in memory.
public sealed class WaitlistActorOfferTests
{
    private static readonly DateTimeOffset Start = new(2099, 1, 2, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Joined = Start.AddDays(-2);
    private static readonly DateTimeOffset Offered = Start.AddDays(-1);
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly SlotId Slot = SlotId.New();

    private static WaitlistEntry PromotedActor(PlatformActorId actor)
    {
        var entry = WaitlistEntry.Join(
            Tenant, BookingSubject.OfActor(actor), Slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false,
            slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: Start, nowUtc: Joined, bookerHasActiveBooking: false);
        entry.TryPromote(membershipValid: true, BookingId.New(), Start, Offered);
        entry.ClearDomainEvents();
        return entry;
    }

    private static CloseQueuedEntryOnBookingHandler CloseAt(InMemoryWaitlist waitlist, DateTimeOffset now) => new(waitlist, new FixedClock(now));

    [Fact]
    public async Task AnActorWhoBooksTheOfferedSeat_HasAcceptedIt()
    {
        var actor = PlatformActorId.New();
        var entry = PromotedActor(actor);
        var seat = entry.PromotedForBookingId;
        var waitlist = new InMemoryWaitlist(entry);

        var closed = await CloseAt(waitlist, Offered.AddMinutes(20)).HandleAsync(
            new CloseQueuedEntryOnBookingCommand(Tenant, BookingSubject.OfActor(actor), Slot), CancellationToken.None);

        Assert.True(closed);
        Assert.Equal(WaitlistStatus.Accepted, entry.Status);
        // The seat is answered AND taken: the key stays, so a redelivered cancellation still promotes nobody (#2575).
        Assert.Equal(seat, entry.PromotedForBookingId);
        var accepted = Assert.Single(entry.DomainEvents.OfType<WaitlistPromotionAccepted>());
        Assert.Equal(BookingSubjectKind.PlatformActor, accepted.SubjectKind);
        Assert.Equal(1, waitlist.Saves);
    }

    [Fact]
    public async Task AnActorWhoBooksAfterTheOfferLapsed_LeavesTheQueueInsteadOfBeingOfferedAgain()
    {
        var actor = PlatformActorId.New();
        var entry = PromotedActor(actor);
        var waitlist = new InMemoryWaitlist(entry);

        await CloseAt(waitlist, entry.PromotionExpiresAtUtc!.Value.AddMinutes(5)).HandleAsync(
            new CloseQueuedEntryOnBookingCommand(Tenant, BookingSubject.OfActor(actor), Slot), CancellationToken.None);

        Assert.Equal(WaitlistStatus.Removed, entry.Status);
        Assert.Equal(CloseQueuedEntryOnBookingHandler.BookedDirectlyReasonCode, entry.RemovalReasonCode);
        Assert.Null(entry.PromotedForBookingId);
    }

    [Fact]
    public async Task AnActorStillQueued_WhoBooksDirectly_LeavesTheQueue()
    {
        var actor = PlatformActorId.New();
        var entry = WaitlistEntry.Join(
            Tenant, BookingSubject.OfActor(actor), Slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false,
            slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: Start, nowUtc: Joined, bookerHasActiveBooking: false);
        var waitlist = new InMemoryWaitlist(entry);

        await CloseAt(waitlist, Offered).HandleAsync(
            new CloseQueuedEntryOnBookingCommand(Tenant, BookingSubject.OfActor(actor), Slot), CancellationToken.None);

        Assert.Equal(WaitlistStatus.Removed, entry.Status);
        Assert.Equal(CloseQueuedEntryOnBookingHandler.BookedDirectlyReasonCode, entry.RemovalReasonCode);
    }

    [Fact]
    public async Task AnActorWithNoEntry_IsANoOp()
    {
        var waitlist = new InMemoryWaitlist();

        var closed = await CloseAt(waitlist, Offered).HandleAsync(
            new CloseQueuedEntryOnBookingCommand(Tenant, BookingSubject.OfActor(PlatformActorId.New()), Slot), CancellationToken.None);

        Assert.False(closed);
        Assert.Equal(0, waitlist.Saves);
    }

    // A studio's own class is untouched: a CLIENT whose offer is open is not closed by their booking (the expiry job ends it, as before), and
    // the actor-only lookup is never made for them.
    [Fact]
    public async Task AClientWithAnOpenOffer_IsNotTouchedByTheirBooking()
    {
        var client = ClientId.New();
        var entry = WaitlistEntry.Join(
            Tenant, client, Slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false,
            slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: Start, nowUtc: Joined, bookerHasActiveBooking: false);
        entry.TryPromote(membershipValid: true, BookingId.New(), Start, Offered);
        var waitlist = new InMemoryWaitlist(entry);

        var closed = await CloseAt(waitlist, Offered.AddMinutes(20)).HandleAsync(
            new CloseQueuedEntryOnBookingCommand(Tenant, client, Slot), CancellationToken.None);

        Assert.False(closed);
        Assert.Equal(WaitlistStatus.Promoted, entry.Status);
        Assert.Equal(0, waitlist.PromotedLookups);
    }

    [Fact]
    public async Task DecliningAnActorsOffer_FreesTheSeat_AndTheActorLeavesTheQueue()
    {
        var entry = PromotedActor(PlatformActorId.New());
        var seat = entry.PromotedForBookingId!.Value;
        var waitlist = new InMemoryWaitlist(entry);

        var freed = await new DeclineWaitlistPromotionHandler(waitlist).HandleAsync(
            new DeclineWaitlistPromotionCommand(Tenant, entry.Id, Offered.AddMinutes(5)), CancellationToken.None);

        Assert.Equal(seat, freed.CancelledBookingId);
        Assert.Equal(entry.Id, freed.LapsedEntryId);
        Assert.Equal(Tenant, freed.TenantId);
        Assert.Equal(WaitlistStatus.Removed, entry.Status);
        Assert.Null(entry.PromotedForBookingId);
        Assert.Equal(BookingSubjectKind.PlatformActor, Assert.Single(entry.DomainEvents.OfType<WaitlistPromotionDeclined>()).SubjectKind);
    }

    [Fact]
    public async Task AnActorsLapsedOffer_FreesTheSeat_AndTheActorGoesBackInTheQueueAtTheirPlace()
    {
        var entry = PromotedActor(PlatformActorId.New());
        var seat = entry.PromotedForBookingId!.Value;
        var waitlist = new InMemoryWaitlist(entry);

        var freed = Assert.Single(await new ExpireWaitlistPromotionsHandler(waitlist).HandleAsync(
            new ExpireWaitlistPromotionsCommand(entry.PromotionExpiresAtUtc!.Value.AddMinutes(1)), CancellationToken.None));

        Assert.Equal(seat, freed.CancelledBookingId);
        Assert.Equal(entry.Id, freed.LapsedEntryId);
        Assert.Equal(WaitlistStatus.Queued, entry.Status);
        Assert.Equal(1, entry.Position);
        Assert.Null(entry.PromotedForBookingId);
        Assert.Equal(BookingSubjectKind.PlatformActor, Assert.Single(entry.DomainEvents.OfType<WaitlistPromotionExpired>()).SubjectKind);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class InMemoryWaitlist(params WaitlistEntry[] entries) : IWaitlistRepository
    {
        public int Saves { get; private set; }
        public int PromotedLookups { get; private set; }

        public Task<WaitlistEntry?> FindAsync(WaitlistEntryId id, TenantId tenantId, CancellationToken ct)
            => Task.FromResult(entries.FirstOrDefault(e => e.Id == id && e.TenantId == tenantId));

        public Task<WaitlistEntry?> FindQueuedAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken ct)
            => FindQueuedAsync(tenantId, BookingSubject.OfClient(clientId), slotId, ct);

        public Task<WaitlistEntry?> FindQueuedAsync(TenantId tenantId, BookingSubject subject, SlotId slotId, CancellationToken ct)
            => Task.FromResult(entries.FirstOrDefault(e =>
                e.TenantId == tenantId && e.Subject == subject && e.SlotId == slotId && e.Status == WaitlistStatus.Queued));

        public Task<WaitlistEntry?> FindPromotedAsync(TenantId tenantId, BookingSubject subject, SlotId slotId, CancellationToken ct)
        {
            PromotedLookups++;
            return Task.FromResult(entries.FirstOrDefault(e =>
                e.TenantId == tenantId && e.Subject == subject && e.SlotId == slotId && e.Status == WaitlistStatus.Promoted));
        }

        public Task<IReadOnlyList<WaitlistEntry>> GetExpiredPromotionsAsync(DateTimeOffset now, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<WaitlistEntry>>(entries.Where(e => e.IsPromotionExpired(now)).ToList());

        public Task SaveChangesAsync(CancellationToken ct)
        {
            Saves++;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<WaitlistEntry>> GetQueuedBySlotAsync(TenantId tenantId, SlotId slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<WaitlistEntry?> FindPromotedForBookingAsync(TenantId tenantId, BookingId cancelledBookingId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WaitlistEntry>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WaitlistEntry>> GetBySlotIdsAsync(IReadOnlyCollection<SlotId> slotIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WaitlistEntry>> GetQueuedByClientsAcrossTenantsAsync(IReadOnlyCollection<ClientId> clientIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountQueuedForSlotAsync(TenantId tenantId, SlotId slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> GetNextPositionAsync(TenantId tenantId, SlotId slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(WaitlistEntry entry, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> TrySavePromotionAsync(WaitlistEntry entry, CancellationToken ct) => throw new NotSupportedException();
    }
}
