// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #7373 / D17-Q2…Q5, D18-C8 — the read behind the indicator «Ліміт»: the same count the refusal uses, asked without writing anything.
public sealed class GetOnlineWeekQuotaHandlerTests
{
    private const string Room = "https://zoom.us/j/123456789?room=main";
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Monday = NextMonday(DateTimeOffset.UtcNow.AddDays(30));

    private sealed class KyivZone : IScheduleTimeZone
    {
        public TimeZoneInfo Zone { get; } = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");
    }

    private static DateTimeOffset NextMonday(DateTimeOffset from)
    {
        var d = from.UtcDateTime.Date;
        while (d.DayOfWeek != DayOfWeek.Monday) d = d.AddDays(1);
        return new DateTimeOffset(d.AddHours(10), TimeSpan.Zero);
    }

    private static async Task HoldOnline(FakeScheduleSlotRepository repo, FakeProEntitlementQuery quota, DateTimeOffset start, TenantId? tenant = null, PlatformActorId? actor = null) =>
        await new CreateScheduleSlotHandler(repo, new FakeHallRepository(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository(), quota, new KyivZone())
            .HandleAsync(new CreateScheduleSlotCommand(tenant, "Yoga online", start, start.AddHours(1), 12, "Hatha", CreatedByActorId: actor, Format: ClassFormat.Online, MeetingLink: Room), CancellationToken.None);

    private static GetOnlineWeekQuotaHandler Handler(FakeScheduleSlotRepository repo, FakeProEntitlementQuery quota) => new(repo, quota, new KyivZone());

    [Fact]
    public async Task AWeekWithNoOnlineClass_IsFree()
    {
        var repo = new FakeScheduleSlotRepository();
        var quota = new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 1);

        var answer = await Handler(repo, quota).HandleAsync(new GetOnlineWeekQuotaQuery(Studio, null, [Monday]), CancellationToken.None);

        Assert.Equal(1, answer.Limit);
        Assert.True(answer.IsFree);
        Assert.True(answer.WeekFromUtc <= Monday && Monday < answer.WeekToUtc);
        Assert.Equal(DayOfWeek.Monday, answer.WeekStart.DayOfWeek);
        Assert.Equal(DateOnly.FromDateTime(Monday.UtcDateTime), answer.WeekStart);
    }

    [Fact]
    public async Task AWeekHoldingTheLimit_IsTaken()
    {
        var repo = new FakeScheduleSlotRepository();
        var quota = new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 1);
        await HoldOnline(repo, quota, Monday, Studio);

        var answer = await Handler(repo, quota).HandleAsync(new GetOnlineWeekQuotaQuery(Studio, null, [Monday.AddDays(3)]), CancellationToken.None);

        Assert.False(answer.IsFree);
        Assert.True(answer.WeekFromUtc <= Monday && Monday < answer.WeekToUtc);
    }

    // D23-R1 / #7445 — the tariff screen draws «0 з 1» / «1 з 1»: the count of the checked week, not of any other week and not of another owner.
    [Fact]
    public async Task Used_IsTheOwnersOnlineClassesOfTheCheckedWeek()
    {
        var repo = new FakeScheduleSlotRepository();
        var quota = new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 3);
        await HoldOnline(repo, quota, Monday, Studio);
        await HoldOnline(repo, quota, Monday.AddDays(1), Studio);
        await HoldOnline(repo, quota, Monday.AddDays(7), Studio);
        await HoldOnline(repo, quota, Monday, TenantId.New());

        var thisWeek = await Handler(repo, quota).HandleAsync(new GetOnlineWeekQuotaQuery(Studio, null, [Monday.AddDays(2)]), CancellationToken.None);
        var emptyWeek = await Handler(repo, quota).HandleAsync(new GetOnlineWeekQuotaQuery(Studio, null, [Monday.AddDays(14)]), CancellationToken.None);

        Assert.Equal(2, thisWeek.Used);
        Assert.Equal(0, emptyWeek.Used);
    }

    [Fact]
    public async Task TheNextWeek_IsFree_WhenOnlyThisOneIsTaken()
    {
        var repo = new FakeScheduleSlotRepository();
        var quota = new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 1);
        await HoldOnline(repo, quota, Monday, Studio);

        var answer = await Handler(repo, quota).HandleAsync(new GetOnlineWeekQuotaQuery(Studio, null, [Monday.AddDays(7)]), CancellationToken.None);

        Assert.True(answer.IsFree);
    }

    [Fact]
    public async Task ProHasNoLimit_SoThereIsNothingToShow()
    {
        var repo = new FakeScheduleSlotRepository();
        var quota = new FakeProEntitlementQuery(studioIsPro: true, freeOnlineClassesPerWeek: 0);
        await HoldOnline(repo, quota, Monday, Studio);

        var answer = await Handler(repo, quota).HandleAsync(new GetOnlineWeekQuotaQuery(Studio, null, [Monday]), CancellationToken.None);

        Assert.Null(answer.Limit);
        Assert.True(answer.IsFree);
    }

    [Fact]
    public async Task ASeries_ReportsTheFirstTakenWeek()
    {
        var repo = new FakeScheduleSlotRepository();
        var quota = new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 1);
        await HoldOnline(repo, quota, Monday.AddDays(14), Studio);
        await HoldOnline(repo, quota, Monday.AddDays(21), Studio);

        var answer = await Handler(repo, quota).HandleAsync(
            new GetOnlineWeekQuotaQuery(Studio, null, [Monday, Monday.AddDays(7), Monday.AddDays(14), Monday.AddDays(21)]), CancellationToken.None);

        Assert.False(answer.IsFree);
        Assert.True(answer.WeekFromUtc <= Monday.AddDays(14) && Monday.AddDays(14) < answer.WeekToUtc);
    }

    [Fact]
    public async Task ASeriesByItsShape_IsExpandedByTheSameRuleAsTheSave_AndReportsTheFirstTakenWeek()
    {
        var repo = new FakeScheduleSlotRepository();
        var quota = new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 1);
        await HoldOnline(repo, quota, Monday.AddDays(14), Studio);

        var answer = await Handler(repo, quota).HandleAsync(
            new GetOnlineWeekQuotaQuery(Studio, null, [Monday], Series: new OnlineWeekSeries(RecurrenceFrequency.Weekly, 4, null)), CancellationToken.None);

        Assert.False(answer.IsFree);
        Assert.True(answer.WeekFromUtc <= Monday.AddDays(14) && Monday.AddDays(14) < answer.WeekToUtc);
    }

    [Fact]
    public async Task ASeriesThatEndsBeforeTheTakenWeek_IsFree()
    {
        var repo = new FakeScheduleSlotRepository();
        var quota = new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 1);
        await HoldOnline(repo, quota, Monday.AddDays(14), Studio);

        var answer = await Handler(repo, quota).HandleAsync(
            new GetOnlineWeekQuotaQuery(Studio, null, [Monday], Series: new OnlineWeekSeries(RecurrenceFrequency.Weekly, null, Monday.AddDays(8))), CancellationToken.None);

        Assert.True(answer.IsFree);
    }

    [Fact]
    public async Task AStudiosWeek_IsNotAPractitionersWeek()
    {
        var repo = new FakeScheduleSlotRepository();
        var quota = new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 1);
        var actor = PlatformActorId.New();
        await HoldOnline(repo, quota, Monday, Studio);

        var answer = await Handler(repo, quota).HandleAsync(new GetOnlineWeekQuotaQuery(null, actor, [Monday]), CancellationToken.None);

        Assert.True(answer.IsFree);
    }

    [Fact]
    public async Task ASeriesThatExpandsToNothing_IsRefusedLikeNoStart()
    {
        var repo = new FakeScheduleSlotRepository();
        var quota = new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 1);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(repo, quota).HandleAsync(
                new GetOnlineWeekQuotaQuery(Studio, null, [Monday], Series: new OnlineWeekSeries(RecurrenceFrequency.Weekly, 0, null)), CancellationToken.None));

        Assert.Equal("schedule.slot_time_required", ex.Message);
    }

    [Fact]
    public async Task NoStart_IsRefused()
    {
        var repo = new FakeScheduleSlotRepository();
        var quota = new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 1);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(repo, quota).HandleAsync(new GetOnlineWeekQuotaQuery(Studio, null, []), CancellationToken.None));

        Assert.Equal("schedule.slot_time_required", ex.Message);
    }
}
