// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>#7311 slice 2b — the class names of a SET of slot ids in one read, across tenants, against the real server: the ids of two studios
/// answer together, an id that names no class is absent, and a repeated id is asked once. The unit suite of the client uses a double of
/// this interface; this is the half that runs the actual <c>Contains</c> over the converted struct id.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class ScheduleSlotTitleLookupTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public ScheduleSlotTitleLookupTests(OutboxFixture db) => _db = db;

    private SchedulingDbContext Db() => new(new DbContextOptionsBuilder<SchedulingDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private static ScheduleSlot SlotOf(TenantId tenant, string title)
    {
        var start = new DateTimeOffset(DateTimeOffset.UtcNow.AddDays(10).Date, TimeSpan.Zero).AddHours(9);
        return ScheduleSlot.Create(tenant, title, new TimeRange(start, start.AddHours(1)), 8, "yoga", hallId: null);
    }

    [Fact]
    public async Task SlotsOfTwoStudios_AnswerTogether_AndAnUnknownIdIsAbsent()
    {
        var mine = SlotOf(TenantId.New(), "Ранкова хатха");
        var theirs = SlotOf(TenantId.New(), "Вечірня віньяса");
        var unknown = new ScheduleSlotId(Guid.NewGuid());

        await using (var write = Db())
        {
            write.ScheduleSlots.AddRange(mine, theirs);
            await write.SaveChangesAsync();
        }

        await using var read = Db();
        var titles = await new ScheduleSlotTitleLookup(read).GetTitlesAsync([mine.Id, theirs.Id, unknown], CancellationToken.None);

        Assert.Equal(2, titles.Count);
        Assert.Equal("Ранкова хатха", titles[mine.Id]);
        Assert.Equal("Вечірня віньяса", titles[theirs.Id]);
        Assert.False(titles.ContainsKey(unknown));
    }

    [Fact]
    public async Task ARepeatedId_IsOneEntry_AndNoIdsIsAnEmptyAnswerWithoutAQuery()
    {
        var slot = SlotOf(TenantId.New(), "Mat Pilates");
        await using (var write = Db())
        {
            write.ScheduleSlots.Add(slot);
            await write.SaveChangesAsync();
        }

        await using var read = Db();
        var lookup = new ScheduleSlotTitleLookup(read);

        var titles = await lookup.GetTitlesAsync([slot.Id, slot.Id, slot.Id], CancellationToken.None);

        Assert.Equal("Mat Pilates", Assert.Single(titles).Value);
        Assert.Empty(await lookup.GetTitlesAsync([], CancellationToken.None));
    }
}
