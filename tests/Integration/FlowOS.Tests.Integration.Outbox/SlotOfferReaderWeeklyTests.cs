// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>
/// #12147 layer 19 — «щотижня» of the match letter, against the real table: the reader answers weekly for a class whose series, past dates included, keeps a weekly rhythm,
/// and not for a series a few days apart or for a class with no series.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class SlotOfferReaderWeeklyTests : IClassFixture<OutboxFixture>
{
    private static readonly DateTimeOffset Start = new(2099, 6, 3, 17, 0, 0, TimeSpan.Zero);

    private readonly OutboxFixture _db;

    public SlotOfferReaderWeeklyTests(OutboxFixture db) => _db = db;

    private SchedulingDbContext Db() => new(new DbContextOptionsBuilder<SchedulingDbContext>().UseNpgsql(_db.ConnectionString).Options);

    private static ScheduleSlot Date(TenantId space, DateTimeOffset starts, Guid? group)
    {
        var slot = ScheduleSlot.Create(space, "Yin", new TimeRange(starts, starts.AddHours(1)), 8, "yoga", null, recurrenceGroupId: group, eventType: group is null ? ScheduleEventType.Class : ScheduleEventType.Series);
        slot.OpenBooking(nowUtc: Start.AddDays(-30));
        return slot;
    }

    [Fact]
    public async Task AClassOfAWeeklySeries_IsWeekly_AndTheOtherShapesAreNot()
    {
        var space = TenantId.New();
        var weekly = Guid.NewGuid();
        var uneven = Guid.NewGuid();
        var weeklyDates = new[] { Date(space, Start, weekly), Date(space, Start.AddDays(7), weekly), Date(space, Start.AddDays(21), weekly) };
        var unevenDates = new[] { Date(space, Start, uneven), Date(space, Start.AddDays(3), uneven) };
        var single = Date(space, Start, null);

        await using (var db = Db())
        {
            db.ScheduleSlots.AddRange([.. weeklyDates, .. unevenDates, single]);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var offers = (await new EfSlotOfferReader(read).GetAsync(
            [.. weeklyDates.Concat(unevenDates).Append(single).Select(s => s.Id.Value)], CancellationToken.None)).ToDictionary(o => o.SlotId);

        Assert.All(weeklyDates, s => Assert.True(offers[s.Id.Value].Weekly));
        Assert.All(weeklyDates, s => Assert.Equal(weekly, offers[s.Id.Value].Offer));
        Assert.All(unevenDates, s => Assert.False(offers[s.Id.Value].Weekly));
        Assert.False(offers[single.Id.Value].Weekly);
        Assert.Equal(single.Id.Value, offers[single.Id.Value].Offer);
        Assert.All(offers.Values, o => Assert.False(o.Confidential));
    }

    // #13678 — a date of a series and a single class both say when they are confidential.
    [Fact]
    public async Task AConfidentialDate_SaysSo_InASeriesAndAlone()
    {
        var space = TenantId.New();
        var inSeries = Date(space, Start, Guid.NewGuid());
        var alone = Date(space, Start, null);
        inSeries.SetConfidential(true, leaderOwnsTheData: true, hasBookings: false);
        alone.SetConfidentialByDefault(true);

        await using (var db = Db())
        {
            db.ScheduleSlots.AddRange(inSeries, alone);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var offers = await new EfSlotOfferReader(read).GetAsync([inSeries.Id.Value, alone.Id.Value], CancellationToken.None);

        Assert.Equal(2, offers.Count);
        Assert.All(offers, o => Assert.True(o.Confidential));
    }
}
