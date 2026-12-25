// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Integration.Booking.Domain;

// #9981 — the weekly first-touch counts, against a real PostgreSQL: the jsonb attribution column round-trips into a channel,
// the window is half-open, and a tenant-scoped read sees only its own bookings while the operator's (tenant null) sees all.
// The answer carries counts only; its type has no field a tenant, a person or a slot could ride in.
[Trait("Category", "RequiresContainer")]
[Collection(BookingPostgresCollection.Name)]
public sealed class FirstTouchBookingCountsTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    // Monday 2026-11-02 and the Monday after it.
    private static readonly DateTimeOffset WeekOne = new(2026, 11, 2, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset WeekTwo = WeekOne.AddDays(7);
    private static readonly DateTimeOffset ClassStart = new(2026, 12, 1, 18, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"booking_first_touch_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new BookingDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<BookingDbContext> Options() =>
        new DbContextOptionsBuilder<BookingDbContext>().UseNpgsql(_connectionString).Options;

    private static BookingAggregate Booking(TenantId tenant, DateTimeOffset requestedAt, AttributionInfo? attribution) =>
        BookingAggregate.Create(
            tenant, ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: ClassStart, nowUtc: requestedAt, attribution: attribution);

    private static AttributionInfo From(string? source = null, string? medium = null, string? host = null) =>
        AttributionInfo.Capture(source, medium, null, null, null, host)!.Value;

    private async Task SaveAsync(params BookingAggregate[] bookings)
    {
        await using var ctx = new BookingDbContext(Options());
        var repository = new BookingRepository(ctx);
        foreach (var booking in bookings)
            await repository.AddAsync(booking, CancellationToken.None);
        await repository.SaveChangesAsync(CancellationToken.None);
    }

    private async Task<IReadOnlyList<FirstTouchWeek>> CountsAsync(TenantId? tenant, DateTimeOffset from, DateTimeOffset to)
    {
        await using var ctx = new BookingDbContext(Options());
        var handler = new GetFirstTouchBookingCountsQueryHandler(new BookingRepository(ctx));
        return await handler.HandleAsync(new GetFirstTouchBookingCountsQuery(from, to, tenant), CancellationToken.None);
    }

    // #11965 (review of #11990) — a move creates a new booking that keeps the original's attribution. It is the same arrival, so the week counts one
    // QR booking, not two; the operator's platform-wide read and a slot-scoped read skip it alike.
    [Fact]
    public async Task AMovedBooking_IsNotCountedAsASecondArrival()
    {
        var tenant = TenantId.New();
        var original = Booking(tenant, WeekOne, From(source: "qr", medium: "flowos"));
        var moved = BookingAggregate.Create(
            tenant, ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: ClassStart, nowUtc: WeekOne.AddDays(1), attribution: From(source: "qr", medium: "flowos"),
            rescheduledFromBookingId: original.Id.Value);
        await SaveAsync(original, moved);

        var weeks = await CountsAsync(tenant, WeekOne.AddDays(-1), WeekOne.AddDays(6));
        await using var ctx = new BookingDbContext(Options());
        var bySlot = await new BookingRepository(ctx).GetAttributionRowsForSlotsAsync([moved.SlotId, original.SlotId], WeekOne.AddDays(-1), WeekOne.AddDays(6), CancellationToken.None);

        Assert.Equal(1, Assert.Single(weeks).Bookings[AttributionChannel.Qr]);
        Assert.Equal(WeekOne, Assert.Single(bySlot).RequestedAtUtc);
    }

    [Fact]
    public async Task BookingsAreCountedPerWeekAndChannel_FromTheStoredAttribution()
    {
        var tenant = TenantId.New();
        await SaveAsync(
            Booking(tenant, WeekOne, From(host: "www.google.com")),
            Booking(tenant, WeekOne.AddHours(3), From(host: "bing.com")),
            Booking(tenant, WeekOne.AddDays(2), From(source: "instagram", medium: "social")),
            Booking(tenant, WeekOne.AddDays(3), null),
            Booking(tenant, WeekTwo, From(source: "qr", medium: "print")));

        var weeks = await CountsAsync(tenant, WeekOne.AddDays(-1), WeekTwo.AddDays(6));

        Assert.Equal([new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 9)], weeks.Select(w => w.WeekStart));
        Assert.Equal(2, weeks[0].Bookings[AttributionChannel.Organic]);
        Assert.Equal(1, weeks[0].Bookings[AttributionChannel.Social]);
        Assert.Equal(1, weeks[0].Bookings[AttributionChannel.Direct]);
        Assert.Equal(4, weeks[0].Total);
        Assert.Equal(1, weeks[1].Bookings[AttributionChannel.Qr]);
        Assert.Equal(0, weeks[1].Bookings[AttributionChannel.Organic]);
    }

    [Fact]
    public async Task TheWindowIsHalfOpen_ABookingAtTheEndInstantBelongsToTheNextRead()
    {
        var tenant = TenantId.New();
        await SaveAsync(Booking(tenant, WeekOne, From(host: "google.com")), Booking(tenant, WeekTwo, From(host: "google.com")));

        var weeks = await CountsAsync(tenant, WeekOne, WeekTwo);

        Assert.Single(weeks);
        Assert.Equal(1, weeks[0].Total);
    }

    [Fact]
    public async Task ATenantScopedRead_SeesOnlyItsOwnBookings_AndTheOperatorsReadSeesEveryTenants()
    {
        var studioA = TenantId.New();
        var studioB = TenantId.New();
        await SaveAsync(
            Booking(studioA, WeekOne, From(host: "google.com")),
            Booking(studioB, WeekOne, From(host: "google.com")),
            Booking(studioB, WeekOne.AddHours(1), From(host: "google.com")));

        var forA = await CountsAsync(studioA, WeekOne.AddDays(-1), WeekTwo);
        var forB = await CountsAsync(studioB, WeekOne.AddDays(-1), WeekTwo);
        var operatorRead = await CountsAsync(null, WeekOne.AddDays(-1), WeekTwo);

        Assert.Equal(1, forA.Single().Bookings[AttributionChannel.Organic]);
        Assert.Equal(2, forB.Single().Bookings[AttributionChannel.Organic]);
        Assert.Equal(3, operatorRead.Single().Bookings[AttributionChannel.Organic]);
    }

    [Fact]
    public async Task ATenantWithNoBookings_GetsNothing_NotAnotherTenantsNumbers()
    {
        await SaveAsync(Booking(TenantId.New(), WeekOne, From(host: "google.com")));

        var weeks = await CountsAsync(TenantId.New(), WeekOne.AddDays(-1), WeekTwo);

        Assert.Empty(weeks);
    }

    // #9982 / D52-V2a — a teacher's own read: only the bookings of the NAMED classes, whatever tenant holds them; another class's bookings (another teacher's, in the same studio) are not in it, and an empty set is no bookings at all.
    [Fact]
    public async Task ASlotScopedRead_SeesOnlyTheBookingsOfTheNamedClasses_InAnyTenant()
    {
        var studioA = TenantId.New();
        var studioB = TenantId.New();
        var mine = BookingAggregate.Create(studioA, ClientId.New(), SlotId.New(), false, false, true, ClassStart, WeekOne, From(host: "google.com"));
        var mineElsewhere = BookingAggregate.Create(studioB, ClientId.New(), SlotId.New(), false, false, true, ClassStart, WeekOne.AddHours(1), From(source: "instagram", medium: "social"));
        var someoneElses = Booking(studioA, WeekOne.AddHours(2), From(host: "google.com"));
        await SaveAsync(mine, mineElsewhere, someoneElses);

        async Task<IReadOnlyList<FirstTouchWeek>> ForSlotsAsync(params SlotId[] slots)
        {
            await using var ctx = new BookingDbContext(Options());
            return await new GetFirstTouchBookingCountsQueryHandler(new BookingRepository(ctx))
                .HandleAsync(new GetFirstTouchBookingCountsQuery(WeekOne.AddDays(-1), WeekTwo) { Slots = slots }, CancellationToken.None);
        }

        var weeks = await ForSlotsAsync(mine.SlotId, mineElsewhere.SlotId);

        var week = Assert.Single(weeks);
        Assert.Equal(2, week.Total);
        Assert.Equal(1, week.Bookings[AttributionChannel.Organic]);
        Assert.Equal(1, week.Bookings[AttributionChannel.Social]);
        Assert.Empty(await ForSlotsAsync());
        Assert.Equal(1, Assert.Single(await ForSlotsAsync(someoneElses.SlotId)).Total);
    }
}
