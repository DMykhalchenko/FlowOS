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

    public async Task InitializeAsync()
    {
        var databaseName = $"booking_waitlist_subject_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public Task DisposeAsync() => Task.CompletedTask;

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
            await raw.Database.ExecuteSqlInterpolatedAsync(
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
