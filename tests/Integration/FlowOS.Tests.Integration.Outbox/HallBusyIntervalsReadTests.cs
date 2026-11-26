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

/// <summary>D47-P3 (#10828 layer 3d-2) — the minute read against the real repositories: a class that starts on the half hour and a rental window on the quarter come back to the minute, with another
/// studio's rows, a cancelled class and a standing grant in the same tables left out.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class HallBusyIntervalsReadTests : IClassFixture<OutboxFixture>
{
    // One fixed anchor, far enough ahead that no class of the fixture has begun: no wall clock is read (TIME-003).
    private static readonly DateTimeOffset Midnight = new(2030, 11, 5, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Before = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly OutboxFixture _db;

    public HallBusyIntervalsReadTests(OutboxFixture db) => _db = db;

    private SchedulingDbContext Db() => new(new DbContextOptionsBuilder<SchedulingDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task OwnClass_RentedWindow_AndAnotherStudiosRows_AreTold_Apart_ToTheMinute()
    {
        var studio = TenantId.New();
        var neighbour = TenantId.New();
        var date = DateOnly.FromDateTime(Midnight.UtcDateTime);

        await using var db = Db();
        var hall = Hall.Create(studio, "Зал", 12);
        var neighbourHall = Hall.Create(neighbour, "Чужий", 12);
        db.Halls.AddRange(hall, neighbourHall);
        db.ScheduleSlots.Add(ScheduleSlot.Create(
            studio, "Pilates для спини", new TimeRange(Midnight.AddHours(9).AddMinutes(30), Midnight.AddHours(10).AddMinutes(15)), 8, "yoga", hall.Id,
            ownedBy: SlotOwner.Studio(studio)));
        var cancelled = ScheduleSlot.Create(
            studio, "Скасоване", new TimeRange(Midnight.AddHours(12), Midnight.AddHours(13)), 8, "yoga", hall.Id, ownedBy: SlotOwner.Studio(studio));
        cancelled.Cancel("host_cancelled", Before);
        db.ScheduleSlots.Add(cancelled);
        db.ScheduleSlots.Add(ScheduleSlot.Create(
            neighbour, "Чуже", new TimeRange(Midnight.AddHours(9), Midnight.AddHours(10)), 8, "yoga", neighbourHall.Id, ownedBy: SlotOwner.Studio(neighbour)));
        db.LeasedHostGrants.Add(LeasedHostGrant.Project(
            Guid.NewGuid(), studio, PlatformActorId.New(), hall.Id, 0, Midnight.AddHours(14).AddMinutes(15), Midnight.AddHours(15).AddMinutes(45), Before));
        // #7918 — a standing grant over the whole fortnight takes nothing, and the false must survive the column.
        db.LeasedHostGrants.Add(LeasedHostGrant.Project(
            Guid.NewGuid(), studio, PlatformActorId.New(), hall.Id, 0, Midnight.AddDays(-5), Midnight.AddDays(20), Before, forRentalWindow: false));
        await db.SaveChangesAsync();

        await using var read = Db();
        var handler = new GetHallBusyIntervalsHandler(new HallRepository(read), new ScheduleSlotRepository(read), new LeasedHostGrantRepository(read));

        var result = Assert.Single(await handler.HandleAsync(new GetHallBusyIntervalsQuery(studio, hall.Id, date, 1, "UTC"), CancellationToken.None));

        Assert.Equal(2, result.Intervals.Count);
        var own = result.Intervals[0];
        Assert.Equal(Midnight.AddHours(9).AddMinutes(30), own.StartUtc);
        Assert.Equal(Midnight.AddHours(10).AddMinutes(15), own.EndUtc);
        Assert.Equal(HallBusyKind.OwnSchedule, own.Kind);
        Assert.Equal("Pilates для спини", own.Title);
        var rented = result.Intervals[1];
        Assert.Equal(Midnight.AddHours(14).AddMinutes(15), rented.StartUtc);
        Assert.Equal(Midnight.AddHours(15).AddMinutes(45), rented.EndUtc);
        Assert.Equal(HallBusyKind.Rented, rented.Kind);
        Assert.Null(rented.Title);
    }
}
