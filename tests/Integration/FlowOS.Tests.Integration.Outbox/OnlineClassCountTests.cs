// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>#7341 — the count the weekly online quota compares with, against the real query translation (a complex-property owner, a
/// complex-property time range): online only, not cancelled, by owner, inside the window.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class OnlineClassCountTests : IClassFixture<OutboxFixture>
{
    private const string Room = "https://zoom.us/j/123456789?room=main";
    private readonly OutboxFixture _db;

    public OnlineClassCountTests(OutboxFixture db) => _db = db;

    private SchedulingDbContext Db() => new(new DbContextOptionsBuilder<SchedulingDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private static ScheduleSlot Online(TenantId? tenant, PlatformActorId? actor, DateTimeOffset start) =>
        ScheduleSlot.Create(
            tenant, "Online", new TimeRange(start, start.AddHours(1)), 10, "yoga", hallId: null,
            ownedBy: tenant is null ? SlotOwner.Practitioner(actor!.Value) : null,
            format: ClassFormat.Online, meetingLink: Room);

    // #7384 — the move persists: format, venue cleared, link stored, owner and tenant untouched.
    [Fact]
    public async Task AMovedClass_IsStoredAsOnline_WithoutItsHall_AndKeepsItsOwnerAndTenant()
    {
        var studio = TenantId.New();
        var teacher = PlatformActorId.New();
        var start = DateTimeOffset.UtcNow.AddDays(9);
        ScheduleSlotId id;

        await using (var db = Db())
        {
            var hall = Hall.Create(studio, "Зал", 10);
            db.Halls.Add(hall);
            var slot = ScheduleSlot.Create(
                studio, "Хатха", new TimeRange(start, start.AddHours(1)), 8, "yoga", hall.Id,
                ownedBy: SlotOwner.Practitioner(teacher), location: hall.Name);
            db.ScheduleSlots.Add(slot);
            await db.SaveChangesAsync();
            id = slot.Id;
        }

        await using (var db = Db())
        {
            var slot = await db.ScheduleSlots.SingleAsync(s => s.Id == id);
            slot.MoveOnline(Room, DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var stored = await read.ScheduleSlots.AsNoTracking().SingleAsync(s => s.Id == id);
        Assert.Equal(ClassFormat.Online, stored.Format);
        Assert.NotNull(stored.MovedOnlineAtUtc);
        Assert.Null(stored.HallId);
        Assert.Equal(Room, stored.MeetingLink!.Value.Value);
        Assert.Equal(studio, stored.TenantId);
        Assert.Equal(SlotOwner.Practitioner(teacher), stored.Owner);
    }

    [Fact]
    public async Task CountsTheOwnersLiveOnlineClassesInTheWindow_AndNothingElse()
    {
        var studio = TenantId.New();
        var neighbour = TenantId.New();
        var actor = PlatformActorId.New();
        var monday = DateTimeOffset.UtcNow.AddDays(20).Date;
        var from = new DateTimeOffset(monday, TimeSpan.Zero);
        var to = from.AddDays(7);

        await using (var db = Db())
        {
            var cancelled = Online(studio, null, from.AddDays(1));
            db.ScheduleSlots.AddRange(
                Online(studio, null, from.AddDays(2)),
                Online(studio, null, from.AddDays(3)),
                cancelled,
                Online(studio, null, to.AddHours(1)),
                Online(neighbour, null, from.AddDays(2)),
                Online(null, actor, from.AddDays(2)));
            cancelled.Cancel("changed_plans", DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var repo = new ScheduleSlotRepository(read);

        Assert.Equal(2, await repo.CountOnlineByOwnerAsync(SlotOwner.Studio(studio), from, to, default));
        Assert.Equal(1, await repo.CountOnlineByOwnerAsync(SlotOwner.Studio(neighbour), from, to, default));
        Assert.Equal(1, await repo.CountOnlineByOwnerAsync(SlotOwner.Practitioner(actor), from, to, default));
        Assert.Equal(0, await repo.CountOnlineByOwnerAsync(SlotOwner.Studio(TenantId.New()), from, to, default));
    }
}
