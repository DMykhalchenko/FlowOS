// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Application;

// #12078 — both merges carry the retired subject's queue places onto the survivor, so a freed seat is offered to the person, not to a tombstone.
public sealed class MoveWaitlistEntriesOnMergeHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ClassStart = Now.AddDays(3);
    private readonly ClientId _survivor = new(Guid.NewGuid());
    private readonly ClientId _retired = new(Guid.NewGuid());
    private readonly PlatformActorId _survivorActor = PlatformActorId.New();
    private readonly PlatformActorId _retiredActor = PlatformActorId.New();
    private readonly FakeBookingRepository _bookings = new();

    private static (int Moved, int Removed) Counts(MoveWaitlistEntriesOnMergeResult result) => (result.Moved, result.Removed);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static WaitlistEntry Queued(BookingSubject subject, SlotId slot, int position = 1)
    {
        var entry = WaitlistEntry.Join(
            Tenant, subject, slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false,
            slotStatusIsBookingOpen: true, nextPosition: position, slotStartUtc: ClassStart, nowUtc: Now.AddHours(-position),
            bookerHasActiveBooking: false);
        entry.ClearDomainEvents();
        return entry;
    }

    private static WaitlistEntry Promoted(BookingSubject subject, SlotId slot)
    {
        var entry = Queued(subject, slot);
        Assert.True(entry.TryPromote(membershipValid: true, BookingId.New(), ClassStart, Now.AddMinutes(-10)));
        entry.ClearDomainEvents();
        return entry;
    }

    private MoveWaitlistEntriesOnMergeHandler Handler(Queue queue) => new(queue, _bookings, new FixedClock(Now));

    private Task<MoveWaitlistEntriesOnMergeResult> MergeClients(Queue queue) =>
        Handler(queue).ForClientsAsync(Tenant, _survivor, _retired, CancellationToken.None);

    [Fact]
    public async Task EveryPlaceOfTheRetiredClient_MovesToTheSurvivor_WithItsPositionAndOffer()
    {
        var waiting = Queued(BookingSubject.OfClient(_retired), new SlotId(Guid.NewGuid()), position: 3);
        var offered = Promoted(BookingSubject.OfClient(_retired), new SlotId(Guid.NewGuid()));
        var history = Queued(BookingSubject.OfClient(_retired), new SlotId(Guid.NewGuid()));
        history.Remove("left", Now.AddHours(-1));
        history.ClearDomainEvents();
        var queue = new Queue(waiting, offered, history);

        var result = await MergeClients(queue);

        Assert.Equal((3, 0), Counts(result));
        Assert.All([waiting, offered, history], e => Assert.Equal(_survivor.Value, e.SubjectId));
        Assert.Equal(3, waiting.Position);
        Assert.Equal(WaitlistStatus.Promoted, offered.Status);
        Assert.NotNull(offered.PromotedForBookingId);
        var raised = Assert.Single(offered.DomainEvents.OfType<WaitlistEntrySubjectReassignedOnMerge>());
        Assert.Equal(_retired.Value, raised.RetiredSubjectId);
        Assert.Equal(_survivor.Value, raised.SurvivorSubjectId);
        Assert.Equal(1, queue.Saves);
    }

    [Fact]
    public async Task ARetiredQueuePlace_ForAClassTheSurvivorAlreadyWaitsFor_IsClosed_AndTheSurvivorsStays()
    {
        var slot = new SlotId(Guid.NewGuid());
        var survivors = Queued(BookingSubject.OfClient(_survivor), slot, position: 1);
        var retired = Queued(BookingSubject.OfClient(_retired), slot, position: 2);

        var queue = new Queue(survivors, retired);
        var result = await MergeClients(queue);

        Assert.Equal((1, 1), Counts(result));
        Assert.Equal(WaitlistStatus.Removed, retired.Status);
        Assert.Equal(WaitlistEntry.MergedDuplicateReason, retired.RemovalReasonCode);
        Assert.Equal(_survivor.Value, retired.SubjectId);
        Assert.Equal((0, 0), Counts(await MergeClients(queue)));
        Assert.Equal(WaitlistStatus.Queued, survivors.Status);
    }

    [Fact]
    public async Task ARetiredQueuePlace_ForAClassTheSurvivorHasAnOfferFor_IsClosed()
    {
        var slot = new SlotId(Guid.NewGuid());
        var retired = Queued(BookingSubject.OfClient(_retired), slot, position: 2);

        await MergeClients(new Queue(Promoted(BookingSubject.OfClient(_survivor), slot), retired));

        Assert.Equal(WaitlistStatus.Removed, retired.Status);
    }

    [Fact]
    public async Task ARetiredQueuePlace_ForAClassTheSurvivorIsBookedOn_IsClosed()
    {
        var slot = new SlotId(Guid.NewGuid());
        await _bookings.AddAsync(
            BookingAggregate.Create(Tenant, _survivor, slot, tenantSuspended: false, bookerIsSlotInstructor: false,
                slotStatusIsBookingOpen: true, slotStartUtc: ClassStart, nowUtc: Now),
            CancellationToken.None);
        var retired = Queued(BookingSubject.OfClient(_retired), slot);

        var result = await MergeClients(new Queue(retired));

        Assert.Equal((1, 1), Counts(result));
        Assert.Equal(WaitlistStatus.Removed, retired.Status);
    }

    // A live offer is further ahead than any queue place: it moves, and the survivor's own place for that class is the one closed.
    [Fact]
    public async Task ARetiredOffer_Moves_AndClosesTheSurvivorsQueuePlaceForThatClass()
    {
        var slot = new SlotId(Guid.NewGuid());
        var survivors = Queued(BookingSubject.OfClient(_survivor), slot, position: 4);
        var offer = Promoted(BookingSubject.OfClient(_retired), slot);

        var result = await MergeClients(new Queue(survivors, offer));

        Assert.Equal((1, 1), Counts(result));
        Assert.Equal(_survivor.Value, offer.SubjectId);
        Assert.Equal(WaitlistStatus.Promoted, offer.Status);
        Assert.Equal(WaitlistStatus.Removed, survivors.Status);
        Assert.Equal(WaitlistEntry.MergedDuplicateReason, survivors.RemovalReasonCode);
    }

    // #12111 — the survivor holds the class already (a booking, or an offer of their own) and cannot take a second seat: the retired offer is withdrawn
    // at once and its seat returned for the next person, instead of sitting held until it lapses.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARetiredOffer_ForAClassTheSurvivorHolds_IsWithdrawn_AndItsSeatIsReturned(bool survivorBooked)
    {
        var slot = new SlotId(Guid.NewGuid());
        var queue = survivorBooked ? new Queue(Promoted(BookingSubject.OfClient(_retired), slot)) : new Queue(
            Promoted(BookingSubject.OfClient(_survivor), slot), Promoted(BookingSubject.OfClient(_retired), slot));
        var offer = queue.Entries.Single(e => e.SubjectId == _retired.Value);
        var seat = offer.PromotedForBookingId!.Value;
        if (survivorBooked)
            await _bookings.AddAsync(
                BookingAggregate.Create(Tenant, _survivor, slot, tenantSuspended: false, bookerIsSlotInstructor: false,
                    slotStatusIsBookingOpen: true, slotStartUtc: ClassStart, nowUtc: Now),
                CancellationToken.None);

        var result = await MergeClients(queue);

        Assert.Equal((1, 1), Counts(result));
        var freed = Assert.Single(result.Freed);
        Assert.Equal(new FreedSeat(Tenant, slot, seat, offer.Id), freed);
        Assert.Equal(WaitlistStatus.Removed, offer.Status);
        Assert.Equal(WaitlistEntry.MergedDuplicateReason, offer.RemovalReasonCode);
        Assert.Null(offer.PromotedForBookingId);
        Assert.Equal(_survivor.Value, offer.SubjectId);
        var declined = Assert.Single(offer.DomainEvents.OfType<WaitlistPromotionDeclined>());
        Assert.Equal(_retired.Value, declined.ClientId.Value);
        Assert.Equal(seat, declined.FreedBookingId);
    }

    [Fact]
    public async Task ARetiredOffer_TheSurvivorDoesNotHold_FreesNoSeat()
    {
        var result = await MergeClients(new Queue(Promoted(BookingSubject.OfClient(_retired), new SlotId(Guid.NewGuid()))));

        Assert.Empty(result.Freed);
    }

    [Fact]
    public async Task ARedelivery_FindsNothingLeft()
    {
        var queue = new Queue(Queued(BookingSubject.OfClient(_retired), new SlotId(Guid.NewGuid())));
        await MergeClients(queue);

        var again = await MergeClients(queue);

        Assert.Equal((0, 0), Counts(again));
    }

    [Fact]
    public async Task AnotherClientsPlaces_AreNotTouched()
    {
        var stranger = Queued(BookingSubject.OfClient(new ClientId(Guid.NewGuid())), new SlotId(Guid.NewGuid()));
        var queue = new Queue(stranger);

        var result = await MergeClients(queue);

        Assert.Equal((0, 0), Counts(result));
        Assert.NotEqual(_survivor.Value, stranger.SubjectId);
    }

    // The account merge: a person's places in halls (actor entries), across tenants, follow them too.
    [Fact]
    public async Task TheAccountMerge_MovesTheRetiredActorsPlaces_AcrossTenants()
    {
        var offer = Promoted(BookingSubject.OfActor(_retiredActor), new SlotId(Guid.NewGuid()));
        var waiting = Queued(BookingSubject.OfActor(_retiredActor), new SlotId(Guid.NewGuid()));
        var duplicateSlot = new SlotId(Guid.NewGuid());
        var survivors = Queued(BookingSubject.OfActor(_survivorActor), duplicateSlot);
        var duplicate = Queued(BookingSubject.OfActor(_retiredActor), duplicateSlot, position: 2);
        var queue = new Queue(offer, waiting, survivors, duplicate);

        var result = await Handler(queue).ForActorsAsync(_survivorActor, _retiredActor, CancellationToken.None);

        Assert.Equal((3, 1), Counts(result));
        Assert.Equal(_survivorActor.Value, offer.SubjectId);
        Assert.Equal(_survivorActor.Value, waiting.SubjectId);
        Assert.Equal(WaitlistStatus.Removed, duplicate.Status);
        Assert.Equal(WaitlistStatus.Queued, survivors.Status);
    }

    private sealed class Queue(params WaitlistEntry[] entries) : IWaitlistRepository
    {
        public int Saves { get; private set; }

        public IReadOnlyList<WaitlistEntry> Entries => entries;

        public Task<IReadOnlyList<WaitlistEntry>> GetAllByClientAsync(TenantId tenantId, ClientId clientId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<WaitlistEntry>>(entries.Where(e =>
                e.TenantId == tenantId && e.SubjectKind == BookingSubjectKind.Client && e.SubjectId == clientId.Value).ToList());

        public Task<IReadOnlyList<WaitlistEntry>> GetAllByActorAcrossTenantsAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<WaitlistEntry>>(entries.Where(e =>
                e.SubjectKind == BookingSubjectKind.PlatformActor && e.SubjectId == actorId.Value).ToList());

        public Task<WaitlistEntry?> FindQueuedAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken ct)
            => FindQueuedAsync(tenantId, BookingSubject.OfClient(clientId), slotId, ct);

        public Task<WaitlistEntry?> FindQueuedAsync(TenantId tenantId, BookingSubject subject, SlotId slotId, CancellationToken ct)
            => Task.FromResult(entries.FirstOrDefault(e =>
                e.TenantId == tenantId && e.Subject == subject && e.SlotId == slotId && e.Status == WaitlistStatus.Queued));

        public Task<WaitlistEntry?> FindPromotedAsync(TenantId tenantId, BookingSubject subject, SlotId slotId, CancellationToken ct)
            => Task.FromResult(entries.FirstOrDefault(e =>
                e.TenantId == tenantId && e.Subject == subject && e.SlotId == slotId && e.Status == WaitlistStatus.Promoted));

        public Task SaveChangesAsync(CancellationToken ct)
        {
            Saves++;
            return Task.CompletedTask;
        }

        public Task<WaitlistEntry?> FindAsync(WaitlistEntryId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WaitlistEntry>> GetExpiredPromotionsAsync(DateTimeOffset now, CancellationToken ct) => throw new NotSupportedException();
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
