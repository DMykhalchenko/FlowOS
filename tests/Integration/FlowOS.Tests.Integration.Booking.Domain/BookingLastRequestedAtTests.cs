// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Integration.Booking.Domain;

// #7555 (D34-S1 «Активність») — when each space of the operator's list last had a booking requested. A real PostgreSQL, because the query groups by a
// value-converted NULLABLE tenant column and `ids.Contains(...)` over it translates (or throws) only there.
[Trait("Category", "RequiresContainer")]
[Collection(BookingPostgresCollection.Name)]
public sealed class BookingLastRequestedAtTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Anchor = new(2026, 11, 2, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ClassStart = new(2026, 12, 2, 18, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"booking_last_requested_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new BookingDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<BookingDbContext> Options() =>
        new DbContextOptionsBuilder<BookingDbContext>().UseNpgsql(_connectionString).Options;

    private async Task BookAsync(TenantId tenant, DateTimeOffset requestedAt)
    {
        var booking = BookingAggregate.Create(
            tenant, ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: ClassStart, nowUtc: requestedAt);
        await using var ctx = new BookingDbContext(Options());
        var repository = new BookingRepository(ctx);
        await repository.AddAsync(booking, CancellationToken.None);
        await repository.SaveChangesAsync(CancellationToken.None);
    }

    [Fact]
    public async Task EachSpaceGetsItsOwnLatestBooking_AndASpaceWithNoneIsAbsent()
    {
        var busy = TenantId.New();
        var quiet = TenantId.New();
        var never = TenantId.New();
        await BookAsync(busy, Anchor.AddDays(-9));
        await BookAsync(busy, Anchor.AddDays(-2));
        await BookAsync(busy, Anchor.AddDays(-5));
        await BookAsync(quiet, Anchor.AddDays(-30));

        await using var ctx = new BookingDbContext(Options());
        var last = await new BookingRepository(ctx).LastRequestedAtForTenantsAsync([busy, quiet, never], CancellationToken.None);

        Assert.Equal(2, last.Count);
        Assert.Equal(Anchor.AddDays(-2), last[busy]);
        Assert.Equal(Anchor.AddDays(-30), last[quiet]);
        Assert.DoesNotContain(never, last.Keys);
    }

    [Fact]
    public async Task ASpaceNotAskedAbout_IsNeverReturned_AndAnEmptyListAsksNothing()
    {
        var asked = TenantId.New();
        var other = TenantId.New();
        await BookAsync(asked, Anchor);
        await BookAsync(other, Anchor.AddDays(-1));

        await using var ctx = new BookingDbContext(Options());
        var repository = new BookingRepository(ctx);

        Assert.Equal([asked], (await repository.LastRequestedAtForTenantsAsync([asked], CancellationToken.None)).Keys);
        Assert.Empty(await repository.LastRequestedAtForTenantsAsync([], CancellationToken.None));
    }
}
