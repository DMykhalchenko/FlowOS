// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace FlowOS.Tests.Integration.Booking.Domain;

// DEC-282 (#8781) — a waitlist entry's subject is a studio's client OR a person's PlatformActor under the hall's tenant. These pin what only the
// database can: the (kind, id) round trip, that the unique "one queued entry per subject and slot" index holds for an actor, and that the migration
// turns every row that existed before it into a client's — the only thing such a row could have been.
[Trait("Category", "RequiresContainer")]
[Collection(BookingPostgresCollection.Name)]
public sealed class WaitlistSubjectPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Start = new(2099, 1, 2, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = Start.AddDays(-1);
    private const string MigrationBeforeSubject = "20261027080546_AddWaitlistJoinUniqueIndexes";

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"booking_waitlist_subject_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private BookingDbContext NewContext() =>
        new(new DbContextOptionsBuilder<BookingDbContext>().UseNpgsql(_connectionString).Options);

    private static WaitlistEntry ActorEntry(TenantId tenantId, SlotId slotId, PlatformActorId actor, int position) =>
        WaitlistEntry.Join(
            tenantId, BookingSubject.OfActor(actor), slotId, bookerIsSlotInstructor: false, slotAtCapacity: true,
            duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: position,
            slotStartUtc: Start, nowUtc: Now, bookerHasActiveBooking: false);

    [Fact]
    public async Task AnActorsEntry_RoundTrips_AndIsFoundByItsSubject_NotByAClientOfTheSameId()
    {
        await using (var setup = NewContext())
            await setup.Database.MigrateAsync();
        var tenantId = TenantId.New();
        var slotId = SlotId.New();
        var actor = PlatformActorId.New();
        await using (var write = NewContext())
        {
            write.WaitlistEntries.Add(ActorEntry(tenantId, slotId, actor, position: 1));
            await write.SaveChangesAsync();
        }

        await using var read = NewContext();
        var repository = new WaitlistRepository(read);
        var found = await repository.FindQueuedAsync(tenantId, BookingSubject.OfActor(actor), slotId, CancellationToken.None);
        var asClient = await repository.FindQueuedAsync(tenantId, new ClientId(actor.Value), slotId, CancellationToken.None);

        Assert.NotNull(found);
        Assert.Equal(BookingSubjectKind.PlatformActor, found.SubjectKind);
        Assert.Equal(actor.Value, found.SubjectId);
        Assert.Null(asClient);
    }

    [Fact]
    public async Task AnActor_CannotHoldTwoQueuedEntriesForOneSlot()
    {
        await using (var setup = NewContext())
            await setup.Database.MigrateAsync();
        var tenantId = TenantId.New();
        var slotId = SlotId.New();
        var actor = PlatformActorId.New();

        await using var ctx = NewContext();
        ctx.WaitlistEntries.Add(ActorEntry(tenantId, slotId, actor, position: 1));
        ctx.WaitlistEntries.Add(ActorEntry(tenantId, slotId, actor, position: 2));

        await Assert.ThrowsAsync<DbUpdateException>(() => ctx.SaveChangesAsync());
    }

    [Fact]
    public async Task TheClientsQueueReader_NeverReturnsAnActorsEntry()
    {
        await using (var setup = NewContext())
            await setup.Database.MigrateAsync();
        var tenantId = TenantId.New();
        var slotId = SlotId.New();
        var actor = PlatformActorId.New();
        await using (var write = NewContext())
        {
            write.WaitlistEntries.Add(ActorEntry(tenantId, slotId, actor, position: 1));
            await write.SaveChangesAsync();
        }

        await using var read = NewContext();
        var mine = await new WaitlistRepository(read)
            .GetQueuedByClientsAcrossTenantsAsync([new ClientId(actor.Value)], CancellationToken.None);

        Assert.Empty(mine);
    }

    [Fact]
    public async Task AnActorsPromotedEntry_RoundTrips_AndIsFoundByItsSubjectAndTenantOnly()
    {
        await using (var setup = NewContext())
            await setup.Database.MigrateAsync();
        var hall = TenantId.New();
        var slotId = SlotId.New();
        var actor = PlatformActorId.New();
        var freedBooking = BookingId.New();
        var entry = ActorEntry(hall, slotId, actor, position: 1);
        entry.TryPromote(membershipValid: true, freedBooking, Start, Now.AddHours(1));
        await using (var write = NewContext())
        {
            write.WaitlistEntries.Add(entry);
            await write.SaveChangesAsync();
        }

        await using var read = NewContext();
        var repository = new WaitlistRepository(read);
        var found = await repository.FindPromotedAsync(hall, BookingSubject.OfActor(actor), slotId, CancellationToken.None);
        var asClient = await repository.FindPromotedAsync(hall, BookingSubject.OfClient(new ClientId(actor.Value)), slotId, CancellationToken.None);
        var inOtherTenant = await repository.FindPromotedAsync(TenantId.New(), BookingSubject.OfActor(actor), slotId, CancellationToken.None);
        var byBooking = await repository.FindPromotedForBookingAsync(hall, freedBooking, CancellationToken.None);

        Assert.NotNull(found);
        Assert.Equal(WaitlistStatus.Promoted, found.Status);
        Assert.Equal(BookingSubjectKind.PlatformActor, found.SubjectKind);
        Assert.Equal(entry.PromotionExpiresAtUtc, found.PromotionExpiresAtUtc);
        Assert.Equal(freedBooking, found.PromotedForBookingId);
        Assert.Null(asClient);
        Assert.Null(inOtherTenant);
        Assert.Equal(entry.Id, byBooking!.Id);
    }

    [Fact]
    public async Task AnActorsEntry_HasNoClientView_AfterARoundTrip()
    {
        await using (var setup = NewContext())
            await setup.Database.MigrateAsync();
        var tenantId = TenantId.New();
        var slotId = SlotId.New();
        var actor = PlatformActorId.New();
        await using (var write = NewContext())
        {
            write.WaitlistEntries.Add(ActorEntry(tenantId, slotId, actor, position: 1));
            await write.SaveChangesAsync();
        }

        await using var read = NewContext();
        var found = await new WaitlistRepository(read).FindQueuedAsync(tenantId, BookingSubject.OfActor(actor), slotId, CancellationToken.None);

        var ex = Assert.Throws<InvalidOperationException>(() => found!.ClientId);
        Assert.Equal("booking.client_id_not_applicable_for_platform_subject", ex.Message);
        Assert.Equal(actor.Value, found!.Subject.AsPlatformActorId().Value);
    }

    [Fact]
    public async Task AnActorsEntryClosedWithTheClass_IsRemoved_NotQueued_AndItsPositionIsNotReused()
    {
        await using (var setup = NewContext())
            await setup.Database.MigrateAsync();
        var tenantId = TenantId.New();
        var slotId = SlotId.New();
        var actor = PlatformActorId.New();
        var entry = ActorEntry(tenantId, slotId, actor, position: 1);
        entry.CloseBecauseClassCancelled(Now.AddHours(1));
        await using (var write = NewContext())
        {
            write.WaitlistEntries.Add(entry);
            await write.SaveChangesAsync();
        }

        await using var read = NewContext();
        var repository = new WaitlistRepository(read);
        var queued = await repository.FindQueuedAsync(tenantId, BookingSubject.OfActor(actor), slotId, CancellationToken.None);
        var stored = await repository.FindAsync(entry.Id, tenantId, CancellationToken.None);
        var next = await repository.GetNextPositionAsync(tenantId, slotId, CancellationToken.None);

        Assert.Null(queued);
        Assert.Equal(WaitlistStatus.Removed, stored!.Status);
        Assert.Equal("class_cancelled", stored.RemovalReasonCode);
        Assert.Equal(entry.RemovedAtUtc, stored.RemovedAtUtc);
        Assert.Equal(2, next);
    }

    // D27-G2 — the number the host of a hall gets for a practitioner's class counts every queued entry of the slot (the teacher's students among them) and
    // reads from the slot, so it is the same whoever asks; the host's NAMED window is the tenant's own and never carries another tenant's actor.
    [Fact]
    public async Task AnActorsEntry_CountsForTheSlot_AndIsNeverInAnotherTenantsWindow()
    {
        await using (var setup = NewContext())
            await setup.Database.MigrateAsync();
        var hall = TenantId.New();
        var otherStudio = TenantId.New();
        var slotId = SlotId.New();
        await using (var write = NewContext())
        {
            write.WaitlistEntries.Add(ActorEntry(hall, slotId, PlatformActorId.New(), position: 1));
            write.WaitlistEntries.Add(ActorEntry(hall, slotId, PlatformActorId.New(), position: 2));
            await write.SaveChangesAsync();
        }

        await using var read = NewContext();
        var repository = new WaitlistRepository(read);
        var forSlot = await repository.GetBySlotIdsAsync([slotId], CancellationToken.None);
        var inHallWindow = await repository.GetInWindowAsync(hall, Now.AddDays(-1), Now.AddDays(1), CancellationToken.None);
        var inOtherWindow = await repository.GetInWindowAsync(otherStudio, Now.AddDays(-1), Now.AddDays(1), CancellationToken.None);
        var hostSees = await new FlowOS.Modules.Booking.Application.Queries.GetTenantWaitlistInWindowQueryHandler(repository)
            .HandleAsync(new FlowOS.Modules.Booking.Application.Queries.GetTenantWaitlistInWindowQuery(hall, Now.AddDays(-1), Now.AddDays(1)), CancellationToken.None);

        Assert.Equal(2, forSlot.Count(e => e.Status == WaitlistStatus.Queued));
        Assert.Equal(2, inHallWindow.Count);
        Assert.Empty(inOtherWindow);
        Assert.Empty(hostSees);
    }

    [Fact]
    public async Task TheMigration_ReadsEveryExistingRowAsAClientsEntry()
    {
        await using (var old = NewContext())
            await old.GetService<IMigrator>().MigrateAsync(MigrationBeforeSubject);
        var entryId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        await using (var raw = NewContext())
        {
            await raw.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO booking.waitlist_entries (id, tenant_id, client_id, slot_id, status, "position", joined_at_utc)
                VALUES ({entryId}, {tenantId}, {clientId}, {slotId}, 0, 1, {Now})
                """);
        }

        await using (var migrate = NewContext())
            await migrate.Database.MigrateAsync();

        await using var read = NewContext();
        var entry = await new WaitlistRepository(read).FindQueuedAsync(
            new TenantId(tenantId), new ClientId(clientId), new SlotId(slotId), CancellationToken.None);

        Assert.NotNull(entry);
        Assert.Equal(BookingSubjectKind.Client, entry.SubjectKind);
        Assert.Equal(clientId, entry.ClientId.Value);
    }
}
