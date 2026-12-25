// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Integration.Booking.Domain;

// #7486 / DEC-277 item 5 — the host's merge of two clients against a REAL database: FindAllByClientAsync and
// HasActiveBookingForSlotByClientAsync are EF queries over the subject columns that a fake never translates, and the
// move has to be WRITTEN so a fresh context reads the retired client's booking as the survivor's.
[Trait("Category", "RequiresContainer")]
[Collection(BookingPostgresCollection.Name)]
public sealed class MoveBookingsOnClientsMergedPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"booking_clients_merged_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<BookingDbContext> Options() =>
        new DbContextOptionsBuilder<BookingDbContext>().UseNpgsql(_connectionString).Options;

    private static BookingAggregate BookingOf(TenantId tenant, ClientId client, SlotId slot) =>
        BookingAggregate.Create(tenant, client, slot, tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: Now.AddDays(3), nowUtc: Now);

    [Fact]
    public async Task TheRetiredClientsBookings_AreWrittenOntoTheSurvivor_AndASlotTheSurvivorHoldsStaysPut()
    {
        await using (var ctx = new BookingDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        var survivor = new ClientId(Guid.NewGuid());
        var retired = new ClientId(Guid.NewGuid());
        var sharedSlot = SlotId.New();
        var otherSlot = SlotId.New();
        Guid movedId, keptId;

        await using (var ctx = new BookingDbContext(Options()))
        {
            var survivorsOwn = BookingOf(tenant, survivor, sharedSlot);
            var kept = BookingOf(tenant, retired, sharedSlot);
            var moved = BookingOf(tenant, retired, otherSlot);
            ctx.Bookings.AddRange(survivorsOwn, kept, moved);
            await ctx.SaveChangesAsync();
            movedId = moved.Id.Value;
            keptId = kept.Id.Value;
        }

        await using (var ctx = new BookingDbContext(Options()))
        {
            var result = await new MoveBookingsOnClientsMergedHandler(new BookingRepository(ctx), TimeProvider.System)
                .HandleAsync(new MoveBookingsOnClientsMergedCommand(tenant, survivor, retired), CancellationToken.None);

            Assert.Equal(1, result.Moved);
            Assert.Equal(keptId, Assert.Single(result.Kept).Value);
        }

        await using (var ctx = new BookingDbContext(Options()))
        {
            var repository = new BookingRepository(ctx);
            var onSurvivor = await repository.FindAllByClientAsync(tenant, survivor, CancellationToken.None);
            var onRetired = await repository.FindAllByClientAsync(tenant, retired, CancellationToken.None);

            Assert.Contains(onSurvivor, b => b.Id.Value == movedId);
            Assert.Equal(keptId, Assert.Single(onRetired).Id.Value);
            Assert.True(await repository.HasActiveBookingForSlotByClientAsync(tenant, survivor, sharedSlot, CancellationToken.None));
            Assert.False(await repository.HasActiveBookingForSlotByClientAsync(TenantId.New(), survivor, sharedSlot, CancellationToken.None));
        }
    }
}
