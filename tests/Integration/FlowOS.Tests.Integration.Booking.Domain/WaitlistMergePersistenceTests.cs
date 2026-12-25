// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Booking.Domain;

// #12078 — the merge's queue step against PostgreSQL: the two new reads find exactly one subject's places (any status, a client's within its studio, an
// actor's across tenants), and the move saves under the unique «one queued place per subject and class» index.
[Trait("Category", "RequiresContainer")]
[Collection(BookingPostgresCollection.Name)]
public sealed class WaitlistMergePersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Start = new(2099, 1, 2, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = Start.AddDays(-1);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"booking_waitlist_merge_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var setup = NewContext();
        await setup.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private BookingDbContext NewContext() =>
        new(new DbContextOptionsBuilder<BookingDbContext>().UseNpgsql(_connectionString).Options);

    private static (int Moved, int Removed) Counts(MoveWaitlistEntriesOnMergeResult result) => (result.Moved, result.Removed);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static WaitlistEntry Join(TenantId tenant, BookingSubject subject, SlotId slot, int position) =>
        WaitlistEntry.Join(
            tenant, subject, slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false,
            slotStatusIsBookingOpen: true, nextPosition: position, slotStartUtc: Start, nowUtc: Now.AddMinutes(-position),
            bookerHasActiveBooking: false);

    private async Task SaveAsync(params WaitlistEntry[] entries)
    {
        await using var ctx = NewContext();
        ctx.WaitlistEntries.AddRange(entries);
        await ctx.SaveChangesAsync();
    }

    private async Task<WaitlistEntry> ReadAsync(WaitlistEntryId id)
    {
        await using var ctx = NewContext();
        return await ctx.WaitlistEntries.AsNoTracking().SingleAsync(e => e.Id == id);
    }

    private async Task<MoveWaitlistEntriesOnMergeResult> RunAsync(Func<MoveWaitlistEntriesOnMergeHandler, Task<MoveWaitlistEntriesOnMergeResult>> step)
    {
        await using var ctx = NewContext();
        return await step(new MoveWaitlistEntriesOnMergeHandler(new WaitlistRepository(ctx), new BookingRepository(ctx), new FixedClock(Now)));
    }

    [Fact]
    public async Task AClientMerge_MovesThePlaces_ClosesTheDuplicate_AndLeavesOtherStudiosAndClientsAlone()
    {
        var tenant = TenantId.New();
        var survivor = ClientId.New();
        var retired = ClientId.New();
        var shared = SlotId.New();
        var survivorsPlace = Join(tenant, BookingSubject.OfClient(survivor), shared, position: 1);
        var duplicate = Join(tenant, BookingSubject.OfClient(retired), shared, position: 2);
        var own = Join(tenant, BookingSubject.OfClient(retired), SlotId.New(), position: 1);
        var elsewhere = Join(TenantId.New(), BookingSubject.OfClient(retired), SlotId.New(), position: 1);
        var stranger = Join(tenant, BookingSubject.OfClient(ClientId.New()), SlotId.New(), position: 1);
        await SaveAsync(survivorsPlace, duplicate, own, elsewhere, stranger);

        var result = await RunAsync(h => h.ForClientsAsync(tenant, survivor, retired, CancellationToken.None));

        Assert.Equal((2, 1), Counts(result));
        Assert.Equal(survivor.Value, (await ReadAsync(own.Id)).SubjectId);
        var closed = await ReadAsync(duplicate.Id);
        Assert.Equal(WaitlistStatus.Removed, closed.Status);
        Assert.Equal(WaitlistEntry.MergedDuplicateReason, closed.RemovalReasonCode);
        Assert.Equal(survivor.Value, closed.SubjectId);
        Assert.Equal(WaitlistStatus.Queued, (await ReadAsync(survivorsPlace.Id)).Status);
        Assert.Equal(retired.Value, (await ReadAsync(elsewhere.Id)).SubjectId);
        Assert.NotEqual(survivor.Value, (await ReadAsync(stranger.Id)).SubjectId);

        var again = await RunAsync(h => h.ForClientsAsync(tenant, survivor, retired, CancellationToken.None));
        Assert.Equal((0, 0), Counts(again));
    }

    // A retired OFFER for a class the survivor is queued for: the offer moves and the survivor's queued place is closed — saved together without
    // tripping the unique index on queued places.
    [Fact]
    public async Task ARetiredOffer_Moves_AndTheSurvivorsQueuedPlaceIsClosed_InOneSave()
    {
        var tenant = TenantId.New();
        var survivor = ClientId.New();
        var retired = ClientId.New();
        var slot = SlotId.New();
        var survivorsPlace = Join(tenant, BookingSubject.OfClient(survivor), slot, position: 2);
        var offer = Join(tenant, BookingSubject.OfClient(retired), slot, position: 1);
        Assert.True(offer.TryPromote(membershipValid: true, BookingId.New(), Start, Now));
        await SaveAsync(survivorsPlace, offer);

        await RunAsync(h => h.ForClientsAsync(tenant, survivor, retired, CancellationToken.None));

        var moved = await ReadAsync(offer.Id);
        Assert.Equal(survivor.Value, moved.SubjectId);
        Assert.Equal(WaitlistStatus.Promoted, moved.Status);
        Assert.Equal(WaitlistStatus.Removed, (await ReadAsync(survivorsPlace.Id)).Status);
    }

    [Fact]
    public async Task AnAccountMerge_MovesTheRetiredActorsPlaces_InEveryTenant()
    {
        var survivor = PlatformActorId.New();
        var retired = PlatformActorId.New();
        var first = Join(TenantId.New(), BookingSubject.OfActor(retired), SlotId.New(), position: 1);
        var second = Join(TenantId.New(), BookingSubject.OfActor(retired), SlotId.New(), position: 1);
        var asClient = Join(TenantId.New(), BookingSubject.OfClient(new ClientId(retired.Value)), SlotId.New(), position: 1);
        await SaveAsync(first, second, asClient);

        var result = await RunAsync(h => h.ForActorsAsync(survivor, retired, CancellationToken.None));

        Assert.Equal((2, 0), Counts(result));
        Assert.Equal(survivor.Value, (await ReadAsync(first.Id)).SubjectId);
        Assert.Equal(survivor.Value, (await ReadAsync(second.Id)).SubjectId);
        Assert.Equal(retired.Value, (await ReadAsync(asClient.Id)).SubjectId);
    }
}
