// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #8147 — where a person stands in every queue they wait in, across studios. Three claims only a real database can carry, read back through a context that shares nothing with
// the writer: the filter (their clients, still Queued, across tenants), the place counted over the entries STILL queued, and nothing of another person returned.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class GetClientWaitlistPlacesIntegrationTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public GetClientWaitlistPlacesIntegrationTests(OutboxFixture db) => _db = db;

    private BookingDbContext Context() => new(new DbContextOptionsBuilder<BookingDbContext>().UseNpgsql(_db.ConnectionString).Options);

    private static WaitlistEntry Queued(TenantId tenant, ClientId client, SlotId slot, int position)
        => WaitlistEntry.Join(
            tenant, client, slot,
            bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: position,
            slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false);

    private async Task SaveAsync(params WaitlistEntry[] entries)
    {
        await using var db = Context();
        var repo = new WaitlistRepository(db);
        foreach (var entry in entries)
            await repo.AddAsync(entry, CancellationToken.None);
        await repo.SaveChangesAsync(CancellationToken.None);
    }

    private async Task<IReadOnlyList<TenantScopedWaitlistPlaceDto>> ReadAsync(params ClientId[] clients)
    {
        await using var db = Context();
        return await new GetClientWaitlistPlacesAcrossTenantsQueryHandler(new WaitlistRepository(db))
            .HandleAsync(new GetClientWaitlistPlacesAcrossTenantsQuery(clients), CancellationToken.None);
    }

    private static WaitlistEntry QueuedAsActor(TenantId tenant, PlatformActorId actor, SlotId slot, int position)
        => WaitlistEntry.Join(
            tenant, BookingSubject.OfActor(actor), slot,
            bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: position,
            slotStartUtc: new DateTimeOffset(2026, 1, 12, 10, 0, 0, TimeSpan.Zero), nowUtc: new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero), bookerHasActiveBooking: false);

    // #8762 layer 13 (DEC-282): a queue stood in AS an actor, on a practitioner's hall, has no studio client — it is the actor's own, counted in the same line as a client's.
    [Fact]
    public async Task AQueueStoodInAsAnActor_IsThePersonsOwn_WithItsRealPlace_AndNotAnotherActors()
    {
        var hall = new TenantId(Guid.NewGuid());
        var slot = new SlotId(Guid.NewGuid());
        var me = new PlatformActorId(Guid.NewGuid());
        await SaveAsync(
            Queued(hall, ClientId.New(), slot, 1),
            QueuedAsActor(hall, me, slot, 2),
            QueuedAsActor(hall, new PlatformActorId(Guid.NewGuid()), slot, 3));

        await using var db = Context();
        var result = await new GetClientWaitlistPlacesAcrossTenantsQueryHandler(new WaitlistRepository(db))
            .HandleAsync(new GetClientWaitlistPlacesAcrossTenantsQuery([], me), CancellationToken.None);

        var place = Assert.Single(result);
        Assert.Equal(2, place.Place);
        Assert.Equal(hall.Value, place.TenantId);
        Assert.Equal(me.Value, place.ClientId);
    }

    // Positions are stamped at joining and never renumbered: the first in line is promoted, so the person stored at 3 is SECOND, not third.
    [Fact]
    public async Task ThePlace_IsCountedOverTheEntriesStillQueued_NotTheStoredPosition()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var slot = new SlotId(Guid.NewGuid());
        var first = Queued(tenant, ClientId.New(), slot, 1);
        first.TryPromote(membershipValid: true, promotedForBookingId: BookingId.New(), new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero).AddDays(1), new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        var second = Queued(tenant, ClientId.New(), slot, 2);
        var mine = Queued(tenant, ClientId.New(), slot, 3);
        var behind = Queued(tenant, ClientId.New(), slot, 4);
        await SaveAsync(first, second, mine, behind);

        var result = await ReadAsync(mine.ClientId);

        var place = Assert.Single(result);
        Assert.Equal(2, place.Place);
        Assert.Equal(mine.Id.Value, place.EntryId);
    }

    [Fact]
    public async Task AllTheQueuesOfThePerson_AcrossStudios_AreReturned_AndNothingOfAnyoneElse()
    {
        var studioA = new TenantId(Guid.NewGuid());
        var studioB = new TenantId(Guid.NewGuid());
        var slotA = new SlotId(Guid.NewGuid());
        var slotB = new SlotId(Guid.NewGuid());
        var inA = ClientId.New();   // the person is one CRM client per studio
        var inB = ClientId.New();
        var stranger = ClientId.New();
        await SaveAsync(
            Queued(studioA, stranger, slotA, 1),
            Queued(studioA, inA, slotA, 2),
            Queued(studioB, inB, slotB, 1),
            Queued(studioB, stranger, slotB, 2));

        var result = await ReadAsync(inA, inB);

        Assert.Equal(2, result.Count);
        Assert.Equal([(studioA.Value, slotA.Value, 2), (studioB.Value, slotB.Value, 1)], result.OrderBy(r => r.TenantId == studioB.Value).Select(r => (r.TenantId, r.SlotId, r.Place)));
        Assert.DoesNotContain(result, r => r.ClientId == stranger.Value);
    }

    [Fact]
    public async Task APromotedOrRemovedEntryOfThePerson_IsNotAPlace()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var promotedClient = ClientId.New();
        var removedClient = ClientId.New();
        var promoted = Queued(tenant, promotedClient, new SlotId(Guid.NewGuid()), 1);
        promoted.TryPromote(membershipValid: true, promotedForBookingId: BookingId.New(), new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero).AddDays(1), new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        var removed = Queued(tenant, removedClient, new SlotId(Guid.NewGuid()), 1);
        removed.Remove("staff.removed", new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        await SaveAsync(promoted, removed);

        Assert.Empty(await ReadAsync(promotedClient, removedClient));
    }

    [Fact]
    public async Task NoClients_ReadNothing() => Assert.Empty(await ReadAsync());
}
