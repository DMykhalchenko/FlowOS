// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>
/// #10378 — which classes an alarm may hold, against the real table: those of the asked spaces that are open or paused, not online, and RUNNING at the start of the window or STARTING before
/// its end — interval overlap, not «starts inside it» — with another space's rows and every other status in the same table.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class AlarmWindowSlotReaderTests : IClassFixture<OutboxFixture>
{
    private static readonly DateTimeOffset Now = new(2099, 6, 1, 9, 0, 0, TimeSpan.Zero);

    private readonly OutboxFixture _db;

    public AlarmWindowSlotReaderTests(OutboxFixture db) => _db = db;

    private SchedulingDbContext Db() => new(new DbContextOptionsBuilder<SchedulingDbContext>().UseNpgsql(_db.ConnectionString).Options);

    private static ScheduleSlot Open(TenantId space, string title, TimeSpan startsIn, TimeSpan length, ClassFormat format = ClassFormat.InPerson)
    {
        var slot = ScheduleSlot.Create(
            space, title, new TimeRange(Now + startsIn, Now + startsIn + length), 8, "yoga", null,
            format: format, meetingLink: format == ClassFormat.Online ? "https://meet.example.test/room" : null);
        slot.OpenBooking(nowUtc: Now.AddDays(-1));
        return slot;
    }

    [Fact]
    public async Task OnlyTheOpenOrPausedClassesOverlappingTheWindow_OfTheAskedSpaces_AreHoldable()
    {
        var space = TenantId.New();
        var neighbour = TenantId.New();
        var hour = TimeSpan.FromHours(1);

        await using (var db = Db())
        {
            var paused = Open(space, "paused", TimeSpan.FromMinutes(20), hour);
            paused.Pause(Now.AddHours(3), Now);
            var cancelled = Open(space, "cancelled", TimeSpan.FromMinutes(20), hour);
            cancelled.Cancel("test", Now);
            var draft = ScheduleSlot.Create(space, "draft", new TimeRange(Now.AddMinutes(20), Now.AddMinutes(80)), 8, "yoga", null);

            db.ScheduleSlots.AddRange(
                Open(space, "starting-in-59", TimeSpan.FromMinutes(59), hour),
                Open(space, "starting-in-61", TimeSpan.FromMinutes(61), hour),
                Open(space, "running", TimeSpan.FromMinutes(-20), hour),
                Open(space, "ended-30-min-ago", TimeSpan.FromMinutes(-90), hour),
                Open(space, "ends-exactly-now", TimeSpan.FromMinutes(-60), hour),
                Open(space, "online", TimeSpan.FromMinutes(10), hour, ClassFormat.Online),
                paused, cancelled, draft,
                Open(neighbour, "neighbours-running", TimeSpan.FromMinutes(-20), hour));
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var found = await new ScheduleSlotRepository(read).GetHoldableInWindowAsync([space], Now, Now.AddMinutes(60), CancellationToken.None);

        Assert.Equal(["paused", "running", "starting-in-59"], found.Select(s => s.Title).Order().ToArray());
        Assert.All(found, s => Assert.Equal(space, s.TenantId));
    }

    [Fact]
    public async Task NoSpaces_AreNoClasses()
    {
        await using var read = Db();

        Assert.Empty(await new ScheduleSlotRepository(read).GetHoldableInWindowAsync([], Now, Now.AddMinutes(60), CancellationToken.None));
    }
}
