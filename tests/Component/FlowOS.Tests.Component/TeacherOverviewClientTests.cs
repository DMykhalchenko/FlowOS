// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Overview;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;
using AttendanceSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #7463 (DEC-269, D25-K2) — the REAL client behind the overview of a teacher, over fakes of the module repositories: what a foreign studio is allowed to contribute, whose money is counted, and what an unreadable
// source does to the page is decided here, not in a fake of the client.
public sealed class TeacherOverviewClientTests
{
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly TenantId MySpace = TenantId.New();
    private static readonly TenantId ForeignStudio = TenantId.New();

    // Wednesday 14 October 2026, 12:00 in Kyiv.
    private static readonly DateTimeOffset Now = new(2026, 10, 14, 9, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class Sources
    {
        public List<ScheduleSlot> Slots { get; } = [];
        public List<StudioInstructor> Roster { get; } = [];
        public Dictionary<Guid, int> Present { get; } = [];
        public List<(Guid Slot, TrustSubjectRef Subject)> Visits { get; } = [];
        public Func<long> Received { get; set; } = () => 0;
        public List<(TenantId? Tenant, IReadOnlyCollection<Guid> Slots)> VisitReads { get; } = [];
    }

    private static DateTimeOffset Evening(int month, int day) => new(2026, month, day, 16, 0, 0, TimeSpan.Zero);

    private static ScheduleSlot Class(TenantId? tenant, string title, DateTimeOffset start, int capacity, StudioInstructorId? led = null, bool ownedByTeacher = false)
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(tenant, title, new TimeRange(start, start.AddHours(1)), capacity, "Hatha", null, led, ownedBy: ownedByTeacher ? SlotOwner.Practitioner(Teacher) : null);
        slot.OpenBooking(silent: true, nowUtc: start.AddDays(-30));
        return slot;
    }

    private static StudioInstructor Linked(TenantId studio)
    {
        var instructor = StudioInstructor.Create(studio, "Olena");
        instructor.LinkActor(Teacher);
        return instructor;
    }

    private static void Closed(Sources sources, ScheduleSlot slot, int present) => sources.Present[slot.Id.Value] = present;

    private static ITeacherOverviewClient Build(Sources sources)
    {
        var slotRepository = Substitute.For<IScheduleSlotRepository>();
        slotRepository.GetOwnedOrLedInWindowAsync(Arg.Any<PlatformActorId>(), Arg.Any<IReadOnlyList<StudioInstructorId>>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var actor = call.ArgAt<PlatformActorId>(0);
                var led = call.ArgAt<IReadOnlyList<StudioInstructorId>>(1);
                var from = call.ArgAt<DateTimeOffset>(2);
                var to = call.ArgAt<DateTimeOffset>(3);
                return (IReadOnlyList<ScheduleSlot>)[.. sources.Slots.Where(s =>
                    s.ScheduledRange.StartUtc >= from && s.ScheduledRange.StartUtc <= to
                    && ((s.Owner.Kind == SlotOwnerKind.Practitioner && s.Owner.Id == actor.Value) || (s.InstructorId is { } i && led.Contains(i))))];
            });
        var instructors = Substitute.For<IStudioInstructorRepository>();
        instructors.GetByLinkedActorIdsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<StudioInstructor>)[.. sources.Roster.Where(i => i.LinkedActorId is { } a && call.Arg<IReadOnlyList<PlatformActorId>>().Contains(a))]);

        var occurrences = Substitute.For<FlowOS.Modules.Attendance.Application.Queries.IActOccurrenceRepository>();
        occurrences.CountPresentStudentsBySlotsAsync(Arg.Any<TenantId?>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyDictionary<Guid, int>)call.Arg<IReadOnlyCollection<Guid>>().Where(sources.Present.ContainsKey).ToDictionary(id => id, id => sources.Present[id]));
        occurrences.ListPresentStudentsBySlotsAsync(Arg.Any<TenantId?>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var slots = call.Arg<IReadOnlyCollection<Guid>>();
                sources.VisitReads.Add((call.Arg<TenantId?>(), slots));
                return (IReadOnlyList<StudentVisitRef>)[.. sources.Visits.Where(v => slots.Contains(v.Slot)).Select(v => new StudentVisitRef(v.Subject, v.Slot))];
            });

        var payments = Substitute.For<FlowOS.Modules.Payments.Application.Queries.IPaymentRepository>();
        payments.SumReceivedByPayeeInWindowAsync(Arg.Any<ConnectionOwner>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(_ => sources.Received());

        var services = new ServiceCollection();
        services.AddSingleton(slotRepository);
        services.AddSingleton(instructors);
        services.AddSingleton(occurrences);
        services.AddSingleton(payments);
        services.AddScoped<GetLeaderClassesQueryHandler>();
        services.AddScoped<CountPresentStudentsBySlotsQueryHandler>();
        services.AddScoped<ListPresentStudentsBySlotsQueryHandler>();
        services.AddScoped<GetPayeeReceivedInWindowQueryHandler>();

        return new TeacherOverviewClient(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            new StudioTime(new ConfigurationBuilder().Build()), new FixedClock(Now), NullLogger<TeacherOverviewClient>.Instance);
    }

    private static Task<TeacherOverview> Overview(Sources sources) => Build(sources).GetAsync(Teacher, [MySpace], OverviewPeriod.Month, CancellationToken.None);

    private static TrustSubjectRef Student() => TrustSubjectRef.From(PlatformActorId.New());

    [Fact]
    public async Task TheAttendance_IsSummedOverEveryOrganiser_AndTheFillOnlyOverTheClassesWhosePlacesAreTheirs()
    {
        var sources = new Sources();
        var mine = Linked(MySpace);
        var theirs = Linked(ForeignStudio);
        sources.Roster.AddRange([mine, theirs]);
        var personal = Class(null, "Park Yoga", Evening(10, 5), 10, ownedByTeacher: true);
        var inMySpace = Class(MySpace, "My Space Class", Evening(10, 6), 10, mine.Id);
        var inStudio = Class(ForeignStudio, "Studio Class", Evening(10, 7), 40, theirs.Id);
        sources.Slots.AddRange([personal, inMySpace, inStudio]);
        Closed(sources, personal, 8);
        Closed(sources, inMySpace, 6);
        Closed(sources, inStudio, 30);

        var overview = await Overview(sources);

        Assert.Equal(44, overview.Attendance!.Value);
        Assert.Equal(0.7, overview.Fill!.Value);
        Assert.True(overview.HasClosedClass);
        Assert.Equal(
            [(LeaderClassPlace.Studio, LeaderClassPaidTo.Studio, 30), (LeaderClassPlace.Personal, LeaderClassPaidTo.Leader, 8), (LeaderClassPlace.OwnSpace, LeaderClassPaidTo.OwnSpace, 6)],
            overview.Places!.Select(p => (p.Place, p.PaidTo, p.Attendance)));
    }

    [Fact]
    public async Task AnotherLeadersClasses_AndAnUnclosedOne_AreNotTheTeachers()
    {
        var sources = new Sources();
        sources.Roster.Add(Linked(ForeignStudio));
        var colleague = StudioInstructor.Create(ForeignStudio, "Ihor");
        colleague.LinkActor(PlatformActorId.New());
        sources.Roster.Add(colleague);
        var colleagues = Class(ForeignStudio, "Colleague", Evening(10, 5), 10, colleague.Id);
        var notClosed = Class(null, "Not closed", Evening(10, 6), 10, ownedByTeacher: true);
        sources.Slots.AddRange([colleagues, notClosed]);
        Closed(sources, colleagues, 9);

        var overview = await Overview(sources);

        Assert.Equal(0, overview.Attendance!.Value);
        Assert.False(overview.HasClosedClass);
        Assert.Null(overview.Fill);
        Assert.Empty(overview.Places!);
    }

    // D25-T3: what comes to the teacher, and only that. The source is asked about the person as payee, never about a studio.
    [Fact]
    public async Task TheIncome_IsWhatComesToTheTeacher_WithThePreviousPeriod()
    {
        var sources = new Sources { Received = () => 12_600 };

        var income = (await Overview(sources)).Income!;

        Assert.Equal(new OverviewMoney(12_600, 12_600), income);
    }

    [Fact]
    public async Task AFailingPaymentsRead_MakesTheIncomeUnknown_AndLeavesTheOtherSectionsAnswering()
    {
        var sources = new Sources { Received = () => throw new InvalidOperationException("db down") };
        var own = Class(null, "Park Yoga", Evening(10, 5), 10, ownedByTeacher: true);
        sources.Slots.Add(own);
        Closed(sources, own, 4);

        var overview = await Overview(sources);

        Assert.Null(overview.Income);
        Assert.Equal(4, overview.Attendance!.Value);
        Assert.NotNull(overview.NewStudents);
    }

    // D25-K2: the students are read only for the teacher's own classes; a studio's roster never reaches the count, not even as a read.
    [Fact]
    public async Task TheNewStudents_AreCountedOverTheTeachersOwnClassesOnly_AndAForeignStudiosRosterIsNeverRead()
    {
        var sources = new Sources();
        var theirs = Linked(ForeignStudio);
        sources.Roster.Add(theirs);
        var returning = Student();
        var once = Student();
        var old = Student();
        var studiosStudent = Student();
        var firstOwn = Class(null, "Park 1", Evening(10, 5), 10, ownedByTeacher: true);
        var secondOwn = Class(null, "Park 2", Evening(10, 8), 10, ownedByTeacher: true);
        var september = Class(null, "Park September", Evening(9, 3), 10, ownedByTeacher: true);
        var inStudio = Class(ForeignStudio, "Studio Class", Evening(10, 6), 40, theirs.Id);
        sources.Slots.AddRange([firstOwn, secondOwn, september, inStudio]);
        Closed(sources, firstOwn, 2);
        Closed(sources, secondOwn, 1);
        Closed(sources, september, 1);
        Closed(sources, inStudio, 1);
        sources.Visits.AddRange(
        [
            (firstOwn.Id.Value, returning), (secondOwn.Id.Value, returning), (firstOwn.Id.Value, once),
            (september.Id.Value, old), (secondOwn.Id.Value, old), (inStudio.Id.Value, studiosStudent),
        ]);

        var students = (await Overview(sources)).NewStudents!;

        Assert.Equal(new OverviewNewStudents(2, 1, 1), students);
        Assert.DoesNotContain(sources.VisitReads, read => read.Slots.Contains(inStudio.Id.Value));
        Assert.DoesNotContain(sources.VisitReads, read => read.Tenant == ForeignStudio);
    }

    [Fact]
    public async Task APersonWhoOwnsAndLeadsNothing_HasAnEmptyOverview()
    {
        var overview = await Overview(new Sources());

        Assert.Equal(new OverviewCount(0, 0), overview.Attendance);
        Assert.False(overview.HasClosedClass);
        Assert.Equal(new OverviewNewStudents(0, 0, 0), overview.NewStudents);
    }
}
