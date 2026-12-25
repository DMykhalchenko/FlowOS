// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Integration.Booking.Domain;

// #7311 slice 2b — the class (slot id) of a SET of bookings in one read across tenants and without loading the aggregate, against the real
// server: bookings of two studios answer together and an id that names no booking is absent. The unit suite of the client uses a double of
// this interface; this runs the actual Contains over the converted struct id.
[Trait("Category", "RequiresContainer")]
[Collection(BookingPostgresCollection.Name)]
public sealed class BookingSlotLookupTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"booking_slot_lookup_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new BookingDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<BookingDbContext> Options() =>
        new DbContextOptionsBuilder<BookingDbContext>().UseNpgsql(_connectionString).Options;

    private static BookingAggregate BookingFor(SlotId slot) =>
        BookingAggregate.Create(
            TenantId.New(), ClientId.New(), slot, tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: DateTimeOffset.UtcNow.AddHours(2), nowUtc: DateTimeOffset.UtcNow);

    [Fact]
    public async Task BookingsOfTwoStudios_AnswerTogether_AndAnUnknownIdIsAbsent()
    {
        var slotA = SlotId.New();
        var slotB = SlotId.New();
        var first = BookingFor(slotA);
        var second = BookingFor(slotB);
        var unknown = new BookingId(Guid.NewGuid());

        await using (var write = new BookingDbContext(Options()))
        {
            write.Bookings.AddRange(first, second);
            await write.SaveChangesAsync();
        }

        await using var read = new BookingDbContext(Options());
        var slots = await new BookingSlotLookup(read).GetSlotIdsAsync([first.Id, second.Id, unknown], CancellationToken.None);

        Assert.Equal(2, slots.Count);
        Assert.Equal(slotA.Value, slots[first.Id]);
        Assert.Equal(slotB.Value, slots[second.Id]);
        Assert.False(slots.ContainsKey(unknown));
    }

    [Fact]
    public async Task NoIds_IsAnEmptyAnswer()
    {
        await using var read = new BookingDbContext(Options());

        Assert.Empty(await new BookingSlotLookup(read).GetSlotIdsAsync([], CancellationToken.None));
    }
}
