// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Booking.Domain;

// #6178 — capacity is count-then-insert, so only a real database with real concurrent transactions can
// show whether two bookers for the last seat are serialised. Each booker gets its own context, exactly as
// two requests would; many of them race for ONE seat so that, without the slot lock, the overbook is the
// near-certain outcome rather than a timing accident.
[Trait("Category", "RequiresContainer")]
[Collection(BookingPostgresCollection.Name)]
public sealed class ConcurrentBookingCapacityTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const int Bookers = 12;
    private const int Capacity = 3;

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"booking_capacity_race_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new BookingDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<BookingDbContext> Options() =>
        new DbContextOptionsBuilder<BookingDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    [Fact]
    public async Task CreateBooking_ConcurrentBookersForTheLastSeats_NeverExceedCapacity()
    {
        var tenantId = new TenantId(Guid.NewGuid());
        var slotId = SlotId.New();
        var slotStartUtc = DateTimeOffset.UtcNow.AddDays(1);

        var outcomes = await RaceAsync(async ctx =>
        {
            await new CreateBookingHandler(new BookingRepository(ctx)).HandleAsync(
                new CreateBookingCommand(
                    tenantId, ClientId.New(), slotId, Capacity,
                    TenantSuspended: false, BookerIsSlotInstructor: false,
                    SlotStartUtc: slotStartUtc, SlotStatusIsBookingOpen: true)
                { Author = BookingAuthor.Person },
                CancellationToken.None);
        });

        await AssertExactlyCapacityConfirmedAsync(slotId, outcomes);
    }

    [Fact]
    public async Task CreateVenuelessBooking_ConcurrentBookersForTheLastSeats_NeverExceedCapacity()
    {
        var slotId = SlotId.New();
        var slotStartUtc = DateTimeOffset.UtcNow.AddDays(1);

        var outcomes = await RaceAsync(async ctx =>
        {
            await new CreateVenuelessBookingHandler(new BookingRepository(ctx)).HandleAsync(
                new CreateVenuelessBookingCommand(
                    PlatformActorId.From(Guid.NewGuid()), slotId, Capacity,
                    BookerIsSlotInstructor: false, SlotStartUtc: slotStartUtc, SlotStatusIsBookingOpen: true)
                { Author = BookingAuthor.Person },
                CancellationToken.None);
        });

        await AssertExactlyCapacityConfirmedAsync(slotId, outcomes);
    }

    private async Task<IReadOnlyList<string>> RaceAsync(Func<BookingDbContext, Task> book)
    {
        using var start = new ManualResetEventSlim(false);
        var attempts = Enumerable.Range(0, Bookers).Select(_ => Task.Run(async () =>
        {
            await using var ctx = new BookingDbContext(Options());
            await ctx.Database.OpenConnectionAsync();
            start.Wait();
            try
            {
                await book(ctx);
                return "confirmed";
            }
            catch (InvalidOperationException ex)
            {
                return ex.Message;
            }
        })).ToList();

        start.Set();
        return await Task.WhenAll(attempts);
    }

    private async Task AssertExactlyCapacityConfirmedAsync(SlotId slotId, IReadOnlyList<string> outcomes)
    {
        await using var ctx = new BookingDbContext(Options());
        var persisted = await new BookingRepository(ctx).CountConfirmedForSlotsAsync([slotId], CancellationToken.None);

        Assert.Equal(Capacity, persisted[slotId]);
        Assert.Equal(Capacity, outcomes.Count(o => o == "confirmed"));
        Assert.All(outcomes.Where(o => o != "confirmed"), o => Assert.Equal("booking.class_is_full", o));
    }
}
