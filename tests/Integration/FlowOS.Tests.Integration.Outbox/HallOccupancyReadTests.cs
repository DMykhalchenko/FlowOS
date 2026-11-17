// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>#7339 — the occupancy read against the real repositories: the studio's classes, a renter's, and the projected rental
/// windows, with another studio's rows in the same tables.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class HallOccupancyReadTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public HallOccupancyReadTests(OutboxFixture db) => _db = db;

    private SchedulingDbContext Db() => new(new DbContextOptionsBuilder<SchedulingDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task OwnClasses_RentedWindows_AndAnotherStudiosRows_AreTold_Apart()
    {
        var studio = TenantId.New();
        var neighbour = TenantId.New();
        var day = DateTimeOffset.UtcNow.AddDays(10).Date;
        var midnight = new DateTimeOffset(day, TimeSpan.Zero);
        var date = DateOnly.FromDateTime(day);

        await using (var db = Db())
        {
            var hall = Hall.Create(studio, "Зал", 12);
            var neighbourHall = Hall.Create(neighbour, "Чужий", 12);
            db.Halls.AddRange(hall, neighbourHall);
            db.ScheduleSlots.Add(ScheduleSlot.Create(
                studio, "Своє", new TimeRange(midnight.AddHours(9), midnight.AddHours(10)), 8, "yoga", hall.Id));
            db.ScheduleSlots.Add(ScheduleSlot.Create(
                neighbour, "Чуже", new TimeRange(midnight.AddHours(9), midnight.AddHours(10)), 8, "yoga", neighbourHall.Id));
            db.LeasedHostGrants.Add(LeasedHostGrant.Project(
                Guid.NewGuid(), studio, PlatformActorId.New(), hall.Id, 0, midnight.AddHours(14), midnight.AddHours(16), DateTimeOffset.UtcNow));
            // #7918 — a standing grant over the whole fortnight takes no hour, and the false must survive the column.
            db.LeasedHostGrants.Add(LeasedHostGrant.Project(
                Guid.NewGuid(), studio, PlatformActorId.New(), hall.Id, 0, midnight.AddDays(-5), midnight.AddDays(20), midnight,
                forRentalWindow: false));
            db.LeasedHostGrants.Add(LeasedHostGrant.Project(
                Guid.NewGuid(), neighbour, PlatformActorId.New(), neighbourHall.Id, 0, midnight.AddHours(11), midnight.AddHours(12), DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();

            await using var read = Db();
            var handler = new GetHallOccupancyHandler(new HallRepository(read), new ScheduleSlotRepository(read), new LeasedHostGrantRepository(read));

            var result = Assert.Single(await handler.HandleAsync(
                new GetHallOccupancyQuery(studio, hall.Id, date, 1, "UTC", midnight.AddDays(-30)), CancellationToken.None));

            Assert.Equal(HallHourKind.OwnSchedule, result.Hours[9].Kind);
            Assert.Equal(HallHourKind.Free, result.Hours[11].Kind);
            Assert.Equal(HallHourKind.Rented, result.Hours[14].Kind);
            Assert.Equal(HallHourKind.Rented, result.Hours[15].Kind);
            Assert.Equal(21, result.FreeHours);
        }
    }
}
