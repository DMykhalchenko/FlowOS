// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #7341 / DEC-222 — the weekly online-class quota that replaces the Pro-only gate: counted by the owner's non-cancelled online classes in the
// Monday-to-Sunday week of the start, in the owner's zone; Pro has no limit; a series is refused when ANY of its weeks is over.
public sealed class OnlineClassQuotaTests
{
    private const string Room = "https://zoom.us/j/123456789?room=main";
    private static readonly TenantId Studio = TenantId.New();

    // A Monday far enough ahead that every start below is in the future whatever day the suite runs.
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

    private static CreateScheduleSlotHandler Single(FakeScheduleSlotRepository repo, FakeProEntitlementQuery quota) =>
        new(repo, new FakeHallRepository(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository(), quota, new KyivZone());

    private static CreateSlotSeriesHandler Series(FakeScheduleSlotRepository repo, FakeProEntitlementQuery quota) =>
        new(repo, new FakeHallRepository(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository(), quota, new KyivZone());

    private static CreateScheduleSlotCommand Online(DateTimeOffset start, TenantId? tenant = null, PlatformActorId? actor = null) =>
        new(tenant, "Yoga online", start, start.AddHours(1), 12, "Hatha", CreatedByActorId: actor, Format: ClassFormat.Online, MeetingLink: Room);

    [Fact]
    public async Task WithinTheWeeklyLimit_AClassIsCreated_TheNextOneInTheSameWeekIsRefused()
    {
        var repo = new FakeScheduleSlotRepository();
        var quota = new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 1);

        await Single(repo, quota).HandleAsync(Online(Monday, Studio), CancellationToken.None);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Single(repo, quota).HandleAsync(Online(Monday.AddDays(2), Studio), CancellationToken.None));

        Assert.Equal("platform.quota_exceeded.online_classes", ex.Message);
        Assert.Equal(1, await repo.CountOnlineByOwnerAsync(SlotOwner.Studio(Studio), Monday.AddDays(-1), Monday.AddDays(8), CancellationToken.None));
    }

    [Fact]
    public async Task AnotherWeek_HasItsOwnAllowance()
    {
        var repo = new FakeScheduleSlotRepository();
        var quota = new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 1);

        await Single(repo, quota).HandleAsync(Online(Monday, Studio), CancellationToken.None);
        await Single(repo, quota).HandleAsync(Online(Monday.AddDays(7), Studio), CancellationToken.None);

        Assert.Equal(2, await repo.CountOnlineByOwnerAsync(SlotOwner.Studio(Studio), Monday.AddDays(-1), Monday.AddDays(15), CancellationToken.None));
    }

    [Fact]
    public async Task ProHasNoLimit()
    {
        var repo = new FakeScheduleSlotRepository();
        var quota = new FakeProEntitlementQuery(studioIsPro: true, freeOnlineClassesPerWeek: 0);

        for (var i = 0; i < 4; i++)
            await Single(repo, quota).HandleAsync(Online(Monday.AddHours(i * 2), Studio), CancellationToken.None);

        Assert.Equal(4, await repo.CountOnlineByOwnerAsync(SlotOwner.Studio(Studio), Monday.AddDays(-1), Monday.AddDays(8), CancellationToken.None));
    }

    [Fact]
    public async Task ACancelledClass_IsNotCounted()
    {
        var repo = new FakeScheduleSlotRepository();
        var quota = new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 1);

        var first = await Single(repo, quota).HandleAsync(Online(Monday, Studio), CancellationToken.None);
        var stored = await repo.FindAsync(new ScheduleSlotId(first.Id), Studio, CancellationToken.None);
        stored!.Cancel("changed_plans", DateTimeOffset.UtcNow);

        await Single(repo, quota).HandleAsync(Online(Monday.AddDays(1), Studio), CancellationToken.None);

        Assert.Equal(1, await repo.CountOnlineByOwnerAsync(SlotOwner.Studio(Studio), Monday.AddDays(-1), Monday.AddDays(8), CancellationToken.None));
    }

    // Sunday 23:30 in Kyiv and Monday 00:30 are one UTC hour apart in winter and two in summer; the week is the OWNER's, so they are two weeks.
    [Fact]
    public async Task TheWeekIsTheOwnersLocalWeek_NotUtc()
    {
        var repo = new FakeScheduleSlotRepository();
        var quota = new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 1);
        var kyiv = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");
        var sundayNight = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(Monday.AddDays(-1).UtcDateTime.Date.AddHours(23).AddMinutes(30), DateTimeKind.Unspecified), kyiv), TimeSpan.Zero);
        var mondayEarly = sundayNight.AddHours(1);

        await Single(repo, quota).HandleAsync(Online(sundayNight, Studio), CancellationToken.None);
        await Single(repo, quota).HandleAsync(Online(mondayEarly, Studio), CancellationToken.None);

        Assert.Equal(2, await repo.CountOnlineByOwnerAsync(SlotOwner.Studio(Studio), sundayNight.AddDays(-1), mondayEarly.AddDays(1), CancellationToken.None));
    }

    [Fact]
    public async Task AStudiosAndAPractitionersAllowances_AreSeparate()
    {
        var repo = new FakeScheduleSlotRepository();
        var quota = new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 1);
        var actor = PlatformActorId.New();

        await Single(repo, quota).HandleAsync(Online(Monday, Studio), CancellationToken.None);
        await Single(repo, quota).HandleAsync(Online(Monday, tenant: null, actor: actor), CancellationToken.None);

        Assert.Equal(1, await repo.CountOnlineByOwnerAsync(SlotOwner.Practitioner(actor), Monday.AddDays(-1), Monday.AddDays(8), CancellationToken.None));
    }

    [Fact]
    public async Task ASeriesOfThreeWeeks_IsRefused_WhenAnyOneWeekIsAlreadyFull_AndNothingIsWritten()
    {
        var repo = new FakeScheduleSlotRepository();
        var quota = new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 1);
        await Single(repo, quota).HandleAsync(Online(Monday.AddDays(7).AddHours(5), Studio), CancellationToken.None);
        var before = await repo.CountOnlineByOwnerAsync(SlotOwner.Studio(Studio), Monday.AddDays(-1), Monday.AddDays(30), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Series(repo, quota).HandleAsync(
                new CreateSlotSeriesCommand(Studio, "Yoga online", Monday, Monday.AddHours(1), 12, RecurrenceFrequency.Weekly, "Hatha",
                    OccurrenceCount: 3, Format: ClassFormat.Online, MeetingLink: Room),
                CancellationToken.None));

        Assert.Equal("platform.quota_exceeded.online_classes", ex.Message);
        Assert.Equal(before, await repo.CountOnlineByOwnerAsync(SlotOwner.Studio(Studio), Monday.AddDays(-1), Monday.AddDays(30), CancellationToken.None));
    }

    [Fact]
    public async Task ASeriesWithFreeWeeks_IsCreated()
    {
        var repo = new FakeScheduleSlotRepository();
        var quota = new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 1);

        var created = await Series(repo, quota).HandleAsync(
            new CreateSlotSeriesCommand(Studio, "Yoga online", Monday, Monday.AddHours(1), 12, RecurrenceFrequency.Weekly, "Hatha",
                OccurrenceCount: 3, Format: ClassFormat.Online, MeetingLink: Room),
            CancellationToken.None);

        Assert.Equal(3, created.Count);
    }

    [Fact]
    public async Task AnInPersonClass_NeverConsultsTheQuota()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = new FakeHallRepository();
        await halls.AddAsync(Hall.Create(Studio, "Зал", 12), default);
        var quota = new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 0);

        await new CreateScheduleSlotHandler(repo, halls, new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository(), quota, new KyivZone())
            .HandleAsync(new CreateScheduleSlotCommand(Studio, "Yoga", Monday, Monday.AddHours(1), 12, "Hatha"), CancellationToken.None);

        Assert.Empty(quota.StudiosAsked);
        Assert.Empty(quota.ActorsAsked);
    }
}
