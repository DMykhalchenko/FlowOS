// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.LearningPaths;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-J4, board LearningPlanStepSeries: «Серія» lists the plan owner's own series — a teacher's wherever they are held, never a studio's
// series the teacher only leads — with the weekdays and the time in the studio's zone.
public sealed class PlanSeriesClientTests
{
    // A Monday; the series below run on Tuesday and Thursday at 17:00 UTC, 19:00 in Kyiv in December.
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Studio = TenantId.New();
    private static readonly TenantId RentedHallStudio = TenantId.New();
    private static readonly PlatformActorId TeacherActor = PlatformActorId.New();

    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static ScheduleSlot Class(TenantId tenant, string title, string discipline, Guid? series, int dayOffset, SlotOwner? owner = null)
    {
        var start = new DateTimeOffset(2026, 12, 15, 17, 0, 0, TimeSpan.Zero).AddDays(dayOffset);
        return ScheduleSlot.CreateHistoricalFixture(tenant, title, new TimeRange(start, start.AddHours(1)), 10, discipline, null,
            recurrenceGroupId: series, eventType: series is null ? ScheduleEventType.Class : ScheduleEventType.Series, ownedBy: owner);
    }

    private Task<IReadOnlyList<PlanSeriesOption>> Read(PlanOwner owner, string? discipline)
    {
        var services = new ServiceCollection();
        services.AddSingleton(_slots);
        var client = new PlanSeriesClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), new FixedClock(Now),
            new StudioTime(new ConfigurationBuilder().Build()));
        return client.GetAsync(owner, discipline, CancellationToken.None);
    }

    [Fact]
    public async Task AStudioPlan_ListsTheStudiosSeriesOfTheDiscipline_OncePerSeries_WithItsDaysAndTime()
    {
        var vinyasa = Guid.NewGuid();
        _slots.GetActiveByTenantAndDateRangeAsync(Studio, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(
            [
                Class(Studio, "Віньяса", "Vinyasa", vinyasa, 0),
                Class(Studio, "Віньяса", "Vinyasa", vinyasa, 2),
                Class(Studio, "Віньяса", "Vinyasa", vinyasa, 7),
                Class(Studio, "Хатха", "Hatha", Guid.NewGuid(), 1),
                Class(Studio, "Разове", "Vinyasa", null, 3),
            ]);

        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("uk");
        try
        {
            var option = Assert.Single(await Read(PlanOwner.Studio(Studio), "Vinyasa"));

            Assert.Equal(vinyasa, option.SeriesId);
            Assert.Equal("Віньяса", option.Title);
            Assert.Equal("вт, чт 19:00", option.When);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    // A class in a rented hall carries the hall's tenant; it is still the teacher's series. A studio's series the teacher only leads is not.
    [Fact]
    public async Task ATeachersPlan_ListsTheSeriesTheTeacherOwns_InARentedHallToo_ButNotOnesTheyOnlyLead()
    {
        var own = Guid.NewGuid();
        _slots.GetOwnedOrLedInWindowAsync(TeacherActor, Arg.Any<IReadOnlyList<StudioInstructorId>>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(
            [
                Class(RentedHallStudio, "Ранкова віньяса", "Vinyasa", own, 0, SlotOwner.Practitioner(TeacherActor)),
                Class(Studio, "Віньяса студії", "Vinyasa", Guid.NewGuid(), 1),
            ]);

        var option = Assert.Single(await Read(PlanOwner.Practitioner(TeacherActor), null));

        Assert.Equal(own, option.SeriesId);
        Assert.Equal(["Vinyasa"], option.Disciplines);
    }
}
