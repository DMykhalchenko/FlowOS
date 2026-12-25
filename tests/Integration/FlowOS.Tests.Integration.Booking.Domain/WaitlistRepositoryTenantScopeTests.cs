// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Booking.Domain;

// #8671 (AUD-BOOK-012) — the tenant filter every tenant-scoped WaitlistRepository read applies, as a stranger. Against a real PostgreSQL, because a
// fake repository has no WHERE clause. The owner's reads come first in each test: a stranger's empty answer proves nothing until the same call,
// made as the owner, has shown it can answer yes. The reads that are cross-tenant by design (the caller's clients, the slot set, the lapsed offers)
// are not here; they are not tenant-scoped.
[Trait("Category", "RequiresContainer")]
[Collection(BookingPostgresCollection.Name)]
public sealed class WaitlistRepositoryTenantScopeTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset ClassStart = new(2026, 11, 2, 18, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset JoinedAt = ClassStart - TimeSpan.FromDays(2);
    private static readonly DateTimeOffset PromotedAt = ClassStart - TimeSpan.FromDays(1);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"waitlist_tenant_scope_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new BookingDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<BookingDbContext> Options() =>
        new DbContextOptionsBuilder<BookingDbContext>().UseNpgsql(_connectionString).Options;

    private static WaitlistEntry Queued(TenantId tenant, ClientId client, SlotId slot, int position) =>
        WaitlistEntry.Join(
            tenant, client, slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false,
            slotStatusIsBookingOpen: true, nextPosition: position, slotStartUtc: ClassStart, nowUtc: JoinedAt, bookerHasActiveBooking: false);

    private static WaitlistEntry Promoted(TenantId tenant, ClientId client, SlotId slot, BookingId freedBooking)
    {
        var entry = Queued(tenant, client, slot, position: 1);
        entry.TryPromote(membershipValid: true, freedBooking, ClassStart, PromotedAt);
        return entry;
    }

    private async Task SaveAsync(params WaitlistEntry[] entries)
    {
        await using var ctx = new BookingDbContext(Options());
        var repository = new WaitlistRepository(ctx);
        foreach (var entry in entries)
            await repository.AddAsync(entry, CancellationToken.None);
        await repository.SaveChangesAsync(CancellationToken.None);
    }

    [Fact]
    public async Task EveryTenantScopedRead_AsAnotherTenant_ReturnsNothing()
    {
        var owner = TenantId.New();
        var stranger = TenantId.New();
        var queuedClient = ClientId.New();
        var promotedClient = ClientId.New();
        var queuedSlot = SlotId.New();
        var promotedSlot = SlotId.New();
        var freedBooking = BookingId.New();
        var queued = Queued(owner, queuedClient, queuedSlot, position: 1);
        await SaveAsync(queued, Promoted(owner, promotedClient, promotedSlot, freedBooking));

        await using var ctx = new BookingDbContext(Options());
        var repository = new WaitlistRepository(ctx);
        var from = JoinedAt.AddHours(-1);
        var to = JoinedAt.AddHours(1);

        Assert.NotNull(await repository.FindAsync(queued.Id, owner, CancellationToken.None));
        Assert.NotNull(await repository.FindQueuedAsync(owner, queuedClient, queuedSlot, CancellationToken.None));
        Assert.NotNull(await repository.FindQueuedAsync(owner, BookingSubject.OfClient(queuedClient), queuedSlot, CancellationToken.None));
        Assert.NotNull(await repository.FindPromotedAsync(owner, BookingSubject.OfClient(promotedClient), promotedSlot, CancellationToken.None));
        Assert.NotNull(await repository.FindPromotedForBookingAsync(owner, freedBooking, CancellationToken.None));
        Assert.Equal(2, (await repository.GetInWindowAsync(owner, from, to, CancellationToken.None)).Count);
        Assert.Single(await repository.GetQueuedBySlotAsync(owner, queuedSlot, CancellationToken.None));
        Assert.Equal(1, await repository.CountQueuedForSlotAsync(owner, queuedSlot, CancellationToken.None));
        Assert.Equal(2, await repository.GetNextPositionAsync(owner, queuedSlot, CancellationToken.None));

        Assert.Null(await repository.FindAsync(queued.Id, stranger, CancellationToken.None));
        Assert.Null(await repository.FindQueuedAsync(stranger, queuedClient, queuedSlot, CancellationToken.None));
        Assert.Null(await repository.FindQueuedAsync(stranger, BookingSubject.OfClient(queuedClient), queuedSlot, CancellationToken.None));
        Assert.Null(await repository.FindPromotedAsync(stranger, BookingSubject.OfClient(promotedClient), promotedSlot, CancellationToken.None));
        Assert.Null(await repository.FindPromotedForBookingAsync(stranger, freedBooking, CancellationToken.None));
        Assert.Empty(await repository.GetInWindowAsync(stranger, from, to, CancellationToken.None));
        Assert.Empty(await repository.GetQueuedBySlotAsync(stranger, queuedSlot, CancellationToken.None));
        Assert.Equal(0, await repository.CountQueuedForSlotAsync(stranger, queuedSlot, CancellationToken.None));
        Assert.Equal(1, await repository.GetNextPositionAsync(stranger, queuedSlot, CancellationToken.None));
    }

    [Fact]
    public async Task TheSameClientAndSlot_InTwoTenants_AreTwoEntries_EachFoundOnlyByItsOwnTenant()
    {
        var first = TenantId.New();
        var second = TenantId.New();
        var client = ClientId.New();
        var slot = SlotId.New();
        var inFirst = Queued(first, client, slot, position: 1);
        var inSecond = Queued(second, client, slot, position: 1);
        await SaveAsync(inFirst);
        await SaveAsync(inSecond);

        await using var ctx = new BookingDbContext(Options());
        var repository = new WaitlistRepository(ctx);

        Assert.Equal(inFirst.Id, (await repository.FindQueuedAsync(first, client, slot, CancellationToken.None))!.Id);
        Assert.Equal(inSecond.Id, (await repository.FindQueuedAsync(second, client, slot, CancellationToken.None))!.Id);
        Assert.Null(await repository.FindAsync(inFirst.Id, second, CancellationToken.None));
        Assert.Null(await repository.FindAsync(inSecond.Id, first, CancellationToken.None));
    }
}
