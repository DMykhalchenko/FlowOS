// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Integration.Booking.Domain;

// #8370 — the choice to settle at the studio is stored and read back through the real server: the column exists after the migration, a booking without the choice reads false, and the command sets it for the one booking it names.
[Trait("Category", "RequiresContainer")]
[Collection(BookingPostgresCollection.Name)]
public sealed class BookingPayAtStudioPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2030, 6, 1, 8, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"booking_pay_at_studio_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new BookingDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<BookingDbContext> Options() =>
        new DbContextOptionsBuilder<BookingDbContext>().UseNpgsql(_connectionString).Options;

    private static BookingAggregate BookingFor(SlotId slot)
    {
        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), slot, tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: Now.AddHours(2), nowUtc: Now);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
        return booking;
    }

    [Fact]
    public async Task TheCommandSetsTheChoiceOnTheNamedBookingOnly_AndItReadsBack()
    {
        var slot = SlotId.New();
        var chosen = BookingFor(slot);
        var other = BookingFor(slot);
        await using (var write = new BookingDbContext(Options()))
        {
            write.Bookings.AddRange(chosen, other);
            await write.SaveChangesAsync();
        }

        await using (var act = new BookingDbContext(Options()))
            await new ChooseBookingPayAtStudioHandler(new BookingRepository(act))
                .HandleAsync(new ChooseBookingPayAtStudioCommand(chosen.Id, slot), CancellationToken.None);

        await using var read = new BookingDbContext(Options());
        var rows = await read.Bookings.Where(b => b.SlotId == slot).ToListAsync();
        Assert.True(rows.Single(b => b.Id == chosen.Id).PayAtStudioChosen);
        Assert.False(rows.Single(b => b.Id == other.Id).PayAtStudioChosen);
    }
}
