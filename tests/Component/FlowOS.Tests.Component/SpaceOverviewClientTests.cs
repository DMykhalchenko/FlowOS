// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.CRM;
using FlowOS.Web.Overview;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #7462 (DEC-268) — the REAL client behind the overview of a space, over fakes of the module repositories. A bUnit test with a fake ISpaceOverviewClient would only prove the fake was called; which
// classes count, how the income is split and what an unreadable source does to the page is decided here.
public sealed class SpaceOverviewClientTests
{
    private static readonly TenantId Space = TenantId.New();

    // Wednesday 14 October 2026, 12:00 in Kyiv.
    private static readonly DateTimeOffset Now = new(2026, 10, 14, 9, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static ScheduleSlot Slot(string title, DateTimeOffset startUtc, int capacity = 10) =>
        ScheduleSlot.CreateHistoricalFixture(Space, title, new TimeRange(startUtc, startUtc.AddHours(1)), capacity, "Hatha", null);

    // A class at 19:00 Kyiv time (16:00Z in summer time, 17:00Z after the clocks go back on the 25th — these dates are before it, so 16:00Z).
    private static DateTimeOffset Evening(int month, int day) => new(2026, month, day, 16, 0, 0, TimeSpan.Zero);

    private sealed class Sources
    {
        public List<ScheduleSlot> Slots { get; } = [];
        public Dictionary<Guid, int> Present { get; } = [];
        public Func<long> Received { get; set; } = () => 0;
        public Func<long> Rent { get; set; } = () => 0;
        public List<ClientDto> Joined { get; } = [];
        public Dictionary<Guid, ClientVisitSummary> Visits { get; } = [];
    }

    private static ISpaceOverviewClient Build(Sources sources)
    {
        var slotRepository = Substitute.For<IScheduleSlotRepository>();
        slotRepository.GetInWindowAsync(Arg.Any<TenantId>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<ScheduleSlot>)[.. sources.Slots.Where(s =>
                s.TenantId == call.ArgAt<TenantId>(0) && s.ScheduledRange.StartUtc >= call.ArgAt<DateTimeOffset>(1) && s.ScheduledRange.StartUtc <= call.ArgAt<DateTimeOffset>(2))]);
        var instructors = Substitute.For<IStudioInstructorRepository>();

        var occurrences = Substitute.For<FlowOS.Modules.Attendance.Application.Queries.IActOccurrenceRepository>();
        occurrences.CountPresentStudentsBySlotsAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyDictionary<Guid, int>)call.Arg<IReadOnlyCollection<Guid>>().Where(sources.Present.ContainsKey).ToDictionary(id => id, id => sources.Present[id]));

        var payments = Substitute.For<FlowOS.Modules.Payments.Application.Queries.IPaymentRepository>();
        payments.SumReceivedByTenantInWindowAsync(Arg.Any<TenantId>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(_ => sources.Received());
        var charges = Substitute.For<IRentChargeRepository>();
        charges.SumSettledForLandlordInWindowAsync(Arg.Any<TenantId>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(_ => sources.Rent());

        var services = new ServiceCollection();
        services.AddSingleton(slotRepository);
        services.AddSingleton(instructors);
        services.AddSingleton(occurrences);
        services.AddSingleton(payments);
        services.AddSingleton(charges);
        services.AddScoped<GetTenantSlotsInWindowQueryHandler>();
        services.AddScoped<CountPresentStudentsBySlotsQueryHandler>();
        services.AddScoped<GetTenantReceivedInWindowQueryHandler>();
        services.AddScoped<SumRentSettledForLandlordHandler>();

        var crm = Substitute.For<ICrmAdminClient>();
        crm.GetJoinedInWindowAsync(Arg.Any<TenantId>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<ClientDto>)[.. sources.Joined.Where(c => c.RelationshipStartedAt >= call.ArgAt<DateTimeOffset>(1) && c.RelationshipStartedAt <= call.ArgAt<DateTimeOffset>(2))]);
        var visits = Substitute.For<IClientVisitsClient>();
        visits.GetSummariesAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<ClientDto>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyDictionary<Guid, ClientVisitSummary>)call.Arg<IReadOnlyCollection<ClientDto>>().Where(c => sources.Visits.ContainsKey(c.Id)).ToDictionary(c => c.Id, c => sources.Visits[c.Id]));

        return new SpaceOverviewClient(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), crm, visits,
            new StudioTime(new ConfigurationBuilder().Build()), new FixedClock(Now), NullLogger<SpaceOverviewClient>.Instance);
    }

    private static ClientDto Student(DateTimeOffset joined) =>
        new(Guid.NewGuid(), "Ann", "B", null, null, "Active", true, false, RelationshipStartedAt: joined);

    private static void Close(Sources sources, ScheduleSlot slot, int present)
    {
        sources.Slots.Add(slot);
        sources.Present[slot.Id.Value] = present;
    }

    [Fact]
    public async Task TheNumbers_AreReadFromTheClosedClassesOfThePeriod_AndTheOneBeforeIt()
    {
        var sources = new Sources();
        Close(sources, Slot("Хатха", Evening(10, 5)), 8);
        Close(sources, Slot("Хатха", Evening(10, 7)), 6);
        Close(sources, Slot("Пілатес", Evening(9, 8)), 5);
        sources.Slots.Add(Slot("Не закрите", Evening(10, 9)));
        sources.Slots.Add(Slot("Попереду", Evening(10, 20)));

        var overview = await Build(sources).GetAsync(Space, OverviewPeriod.Month, CancellationToken.None);

        Assert.Equal(new OverviewCount(14, 5), overview.Attendance);
        Assert.Equal(0.7, overview.Fill!.Value);
        Assert.Equal(0.5, overview.Fill.Previous);
        Assert.True(overview.HasClosedClass);
        var row = Assert.Single(overview.Classes!);
        Assert.Equal("Хатха", row.Title);
        Assert.Equal(2, row.Classes);
        var unfinished = Assert.Single(overview.Weeks!, w => w.IsUnfinished);
        Assert.Equal(new DateOnly(2026, 10, 12), unfinished.FirstDay);
    }

    // #7673 (R3c, F14) — a confidential class is out of the breakdown, the attendance and the fill: with it in, the total minus the other classes would be its number.
    [Fact]
    public async Task AConfidentialClass_IsLeftOutOfTheBreakdownAndTheTotals()
    {
        var sources = new Sources();
        Close(sources, Slot("Хатха", Evening(10, 5)), 8);
        var confidential = Slot("Група підтримки", Evening(10, 6));
        confidential.SetConfidential(true, leaderOwnsTheData: true, hasBookings: false);
        Close(sources, confidential, 7);

        var overview = await Build(sources).GetAsync(Space, OverviewPeriod.Month, CancellationToken.None);

        Assert.Equal(8, overview.Attendance!.Value);
        var row = Assert.Single(overview.Classes!);
        Assert.Equal("Хатха", row.Title);
    }

    [Fact]
    public async Task ACancelledClass_AndAnotherSpacesClass_AreNotCounted()
    {
        var sources = new Sources();
        var cancelled = Slot("Скасоване", Evening(10, 5));
        cancelled.Cancel("host-cancelled", Evening(10, 1));
        Close(sources, cancelled, 9);
        Close(sources, ScheduleSlot.CreateHistoricalFixture(TenantId.New(), "Чуже", new TimeRange(Evening(10, 6), Evening(10, 6).AddHours(1)), 10, "Hatha", null), 9);

        var overview = await Build(sources).GetAsync(Space, OverviewPeriod.Month, CancellationToken.None);

        Assert.False(overview.HasClosedClass);
        Assert.Equal(0, overview.Attendance!.Value);
        Assert.Null(overview.Fill);
    }

    [Fact]
    public async Task TheIncome_IsTheStudentsAndTheRentShownApart_AndAddedOnce()
    {
        var sources = new Sources { Received = () => 39_800, Rent = () => 8_400 };

        var income = (await Build(sources).GetAsync(Space, OverviewPeriod.Month, CancellationToken.None)).Income!;

        Assert.Equal(39_800, income.StudentsKopecks);
        Assert.Equal(8_400, income.RentKopecks);
        Assert.Equal(48_200, income.TotalKopecks);
        Assert.Equal(48_200, income.PreviousTotalKopecks);
    }

    // One unreadable source costs its own number and nothing more — and a total with a missing half is unknown, not the half that was read.
    [Fact]
    public async Task APaymentsReadThatFails_MakesTheIncomeUnknown_AndLeavesTheOtherSectionsAnswering()
    {
        var sources = new Sources { Received = () => throw new InvalidOperationException("db down"), Rent = () => 8_400 };
        Close(sources, Slot("Хатха", Evening(10, 5)), 8);

        var overview = await Build(sources).GetAsync(Space, OverviewPeriod.Month, CancellationToken.None);

        Assert.Null(overview.Income!.StudentsKopecks);
        Assert.Equal(8_400, overview.Income.RentKopecks);
        Assert.Null(overview.Income.TotalKopecks);
        Assert.Null(overview.Income.PreviousTotalKopecks);
        Assert.Equal(8, overview.Attendance!.Value);
        Assert.NotNull(overview.NewStudents);
    }

    [Fact]
    public async Task TheNewStudents_AreThoseWhoJoinedInThePeriod_AndTheReturnedAreThoseWhoCameASecondTime()
    {
        var sources = new Sources();
        var came = Student(new DateTimeOffset(2026, 10, 3, 9, 0, 0, TimeSpan.Zero));
        var cameOnce = Student(new DateTimeOffset(2026, 10, 4, 9, 0, 0, TimeSpan.Zero));
        var neverCame = Student(new DateTimeOffset(2026, 10, 5, 9, 0, 0, TimeSpan.Zero));
        var lastMonth = Student(new DateTimeOffset(2026, 9, 5, 9, 0, 0, TimeSpan.Zero));
        sources.Joined.AddRange([came, cameOnce, neverCame, lastMonth]);
        sources.Visits[came.Id] = new ClientVisitSummary(Evening(10, 5), Evening(10, 12), 2);
        sources.Visits[cameOnce.Id] = new ClientVisitSummary(Evening(10, 6), Evening(10, 6), 1);

        var students = (await Build(sources).GetAsync(Space, OverviewPeriod.Month, CancellationToken.None)).NewStudents!;

        Assert.Equal(new OverviewNewStudents(3, 1, 1), students);
    }
}
