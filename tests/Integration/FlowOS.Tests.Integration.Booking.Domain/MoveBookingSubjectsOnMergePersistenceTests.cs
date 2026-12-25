// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Integration.Booking.Domain;

// #6092, DEC-137 §4/§6 — the merge step against a REAL database, for the same reason
// RepointPaymentRecordsOnMergePersistenceTests (#6093) exists: a fake repository's SaveChanges cannot
// prove the re-point was ever WRITTEN, and this step's whole point is that a later request — reading
// the SURVIVOR's venue-less bookings from a fresh context — sees the retired account's booking as its
// own. FindByActorSubjectAsync/HasActiveBookingForSlotByActorAsync are also real EF queries against the
// SubjectKind/SubjectId columns (DEC-119), which a fake never exercises.
[Trait("Category", "RequiresContainer")]
[Collection(BookingPostgresCollection.Name)]
public sealed class MoveBookingSubjectsOnMergePersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"booking_merge_repoint_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<BookingDbContext> Options() =>
        new DbContextOptionsBuilder<BookingDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    [Fact]
    public async Task Merge_MovesTheVenuelessBookingSubjectOntoTheSurvivor_AndPersistsIt()
    {
        await using (var ctx = new BookingDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var survivorAccountId = Guid.NewGuid();
        var retiredAccountId = Guid.NewGuid();
        var slotId = SlotId.New();
        Guid bookingId;

        await using (var ctx = new BookingDbContext(Options()))
        {
            var booking = BookingAggregate.CreateForVenuelessEvent(
                PlatformActorId.From(retiredAccountId), slotId, bookerIsSlotInstructor: false,
                slotStatusIsBookingOpen: true, DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow);
            ctx.Bookings.Add(booking);
            await ctx.SaveChangesAsync();
            bookingId = booking.Id.Value;
        }

        await using (var ctx = new BookingDbContext(Options()))
        {
            await new MoveBookingSubjectsOnMergeHandler(new BookingRepository(ctx))
                .HandleAsync(
                    new MoveBookingSubjectsOnMergeCommand(survivorAccountId, retiredAccountId),
                    CancellationToken.None);
        }

        // A FRESH context: nothing below can be served by a tracked in-memory instance.
        await using (var ctx = new BookingDbContext(Options()))
        {
            var repository = new BookingRepository(ctx);
            var survivorActorId = PlatformActorId.From(survivorAccountId);

            var survivorBookings = await repository.FindByActorSubjectAsync(survivorActorId, CancellationToken.None);
            Assert.Single(survivorBookings, b => b.Id.Value == bookingId);

            var retiredBookings = await repository.FindByActorSubjectAsync(PlatformActorId.From(retiredAccountId), CancellationToken.None);
            Assert.Empty(retiredBookings);

            Assert.True(await repository.HasActiveBookingForSlotByActorAsync(survivorActorId, slotId, CancellationToken.None));
        }
    }

    [Fact]
    public async Task Merge_RunTwiceAcrossFreshContexts_IsIdempotent()
    {
        await using (var ctx = new BookingDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var survivorAccountId = Guid.NewGuid();
        var retiredAccountId = Guid.NewGuid();

        await using (var ctx = new BookingDbContext(Options()))
        {
            var booking = BookingAggregate.CreateForVenuelessEvent(
                PlatformActorId.From(retiredAccountId), SlotId.New(), bookerIsSlotInstructor: false,
                slotStatusIsBookingOpen: true, DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow);
            ctx.Bookings.Add(booking);
            await ctx.SaveChangesAsync();
        }

        var command = new MoveBookingSubjectsOnMergeCommand(survivorAccountId, retiredAccountId);
        for (var i = 0; i < 2; i++)
        {
            await using var ctx = new BookingDbContext(Options());
            await new MoveBookingSubjectsOnMergeHandler(new BookingRepository(ctx))
                .HandleAsync(command, CancellationToken.None);
        }

        await using (var ctx = new BookingDbContext(Options()))
        {
            var survivorBookings = await new BookingRepository(ctx)
                .FindByActorSubjectAsync(PlatformActorId.From(survivorAccountId), CancellationToken.None);
            Assert.Single(survivorBookings);
        }
    }
}
