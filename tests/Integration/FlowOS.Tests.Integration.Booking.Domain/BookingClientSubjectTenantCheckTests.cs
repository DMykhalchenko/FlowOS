// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Integration.Booking.Domain;

// #8674 / AUD-BOOK-010 — a Client subject always has a tenant, held by the database and not only by the factories; a PlatformActor subject may have one or not (DEC-276).
[Trait("Category", "RequiresContainer")]
[Collection(BookingPostgresCollection.Name)]
public sealed class BookingClientSubjectTenantCheckTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2030, 6, 1, 8, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"booking_client_tenant_check_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new BookingDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<BookingDbContext> Options() =>
        new DbContextOptionsBuilder<BookingDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task AClientBookingWithoutATenant_IsRefusedByTheDatabase()
    {
        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: Now.AddHours(2), nowUtc: Now);
        await using (var write = new BookingDbContext(Options()))
        {
            write.Bookings.Add(booking);
            await write.SaveChangesAsync();
        }

        await using var act = new BookingDbContext(Options());
        var ex = await Assert.ThrowsAsync<PostgresException>(
            () => act.Database.ExecuteSqlRawAsync("update booking.bookings set tenant_id = null where id = {0}", booking.Id.Value));

        Assert.Equal("23514", ex.SqlState);
        Assert.Equal("ck_bookings_client_subject_has_tenant", ex.ConstraintName);
    }

    [Fact]
    public async Task APlatformActorBooking_WithAndWithoutATenant_IsAccepted()
    {
        var venueless = BookingAggregate.CreateForVenuelessEvent(
            PlatformActorId.New(), SlotId.New(), bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, Now.AddHours(2), Now);
        var inAHall = BookingAggregate.CreateForActorOnTenantSlot(
            PlatformActorId.New(), TenantId.New(), SlotId.New(), slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, Now.AddHours(2), Now);

        await using var write = new BookingDbContext(Options());
        write.Bookings.AddRange(venueless, inAHall);
        await write.SaveChangesAsync();

        await using var read = new BookingDbContext(Options());
        Assert.Equal(2, await read.Bookings.CountAsync(b => b.Id == venueless.Id || b.Id == inAHall.Id));
    }
}
