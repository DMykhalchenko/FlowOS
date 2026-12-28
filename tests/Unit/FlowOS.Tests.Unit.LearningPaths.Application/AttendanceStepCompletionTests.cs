using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.LearningPaths.Application;

// #7392 (D20-L3) — an attended class closes the plan step that waits for its discipline, once per class.
public class AttendanceStepCompletionTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly Guid Client = Guid.NewGuid();
    private static readonly PlatformActorId Me = PlatformActorId.New();
    private static readonly DateTimeOffset Now = new(2026, 11, 15, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeLearningPathRepository _paths = new();
    private readonly FakeEnrollmentRepository _enrollments = new();

    private (LearningPath Path, Enrollment Enrollment) Enrolled(params string?[] disciplines)
    {
        var path = LearningPath.Create(PlanOwner.Studio(Tenant), "vinyasa", "Основи віньяси", Now);
        foreach (var (discipline, i) in disciplines.Select((d, i) => (d, i)))
            path.AddStep($"Step {i + 1}", null, isRequired: true, Now, discipline);
        path.Publish(Now);
        var enrollment = Enrollment.Enrol(path, EnrollmentSubject.OfClient(Client), Now);
        _paths.Add(path);
        _enrollments.AddAsync(enrollment, CancellationToken.None);
        return (path, enrollment);
    }

    private CompleteStepsForAttendanceHandler Handler() => new(_enrollments, _paths, new FixedClock(Now));

    private static CompleteStepsForAttendanceCommand Attended(string discipline, Guid occurrence) =>
        new(Me, [EnrollmentSubject.OfClient(Client)], discipline, occurrence);

    [Fact]
    public async Task AClassOfTheStepsDiscipline_ClosesTheFirstWaitingStep()
    {
        var (_, enrollment) = Enrolled("vinyasa", "vinyasa", null);

        var closed = await Handler().HandleAsync(Attended("vinyasa", Guid.NewGuid()), CancellationToken.None);

        Assert.Equal(1, closed);
        Assert.Equal([true, false, false], enrollment.Progress.Select(p => p.IsComplete));
    }

    [Fact]
    public async Task ARedeliveredClass_ClosesNothingMore()
    {
        var (_, enrollment) = Enrolled("vinyasa", "vinyasa");
        var occurrence = Guid.NewGuid();

        await Handler().HandleAsync(Attended("vinyasa", occurrence), CancellationToken.None);
        var again = await Handler().HandleAsync(Attended("vinyasa", occurrence), CancellationToken.None);

        Assert.Equal(0, again);
        Assert.Single(enrollment.Progress, p => p.IsComplete);
    }

    [Fact]
    public async Task ADifferentClass_ClosesTheNextStep()
    {
        var (_, enrollment) = Enrolled("vinyasa", "vinyasa");

        await Handler().HandleAsync(Attended("vinyasa", Guid.NewGuid()), CancellationToken.None);
        await Handler().HandleAsync(Attended("vinyasa", Guid.NewGuid()), CancellationToken.None);

        Assert.All(enrollment.Progress, p => Assert.True(p.IsComplete));
        Assert.Equal(EnrollmentStatus.Completed, enrollment.Status);
    }

    [Fact]
    public async Task AnotherDiscipline_AndAHandStep_CloseNothing_AndTheMatchIsNotCaseSensitive()
    {
        var (_, enrollment) = Enrolled(null, "Vinyasa");

        Assert.Equal(0, await Handler().HandleAsync(Attended("hatha", Guid.NewGuid()), CancellationToken.None));
        Assert.Equal(1, await Handler().HandleAsync(Attended("vinyasa", Guid.NewGuid()), CancellationToken.None));
        Assert.Equal([false, true], enrollment.Progress.Select(p => p.IsComplete));
    }

    [Fact]
    public async Task AnotherPersonsClient_IsNotTouched()
    {
        var (_, enrollment) = Enrolled("vinyasa");

        var closed = await Handler().HandleAsync(
            new CompleteStepsForAttendanceCommand(Me, [EnrollmentSubject.OfClient(Guid.NewGuid())], "vinyasa", Guid.NewGuid()), CancellationToken.None);

        Assert.Equal(0, closed);
        Assert.DoesNotContain(enrollment.Progress, p => p.IsComplete);
    }

    [Fact]
    public async Task TheCredit_NamesThePlanAndWhereItStands_OnlyForTheClassThatClosedAStep()
    {
        Enrolled("vinyasa", "vinyasa", "vinyasa");
        var occurrence = Guid.NewGuid();
        await Handler().HandleAsync(Attended("vinyasa", occurrence), CancellationToken.None);

        var query = new GetClassStepCreditQueryHandler(_enrollments, _paths);
        var credit = Assert.Single(await query.HandleAsync(new GetClassStepCreditQuery(Me, [EnrollmentSubject.OfClient(Client)], occurrence), CancellationToken.None));
        Assert.Equal(("Основи віньяси", 1, 3), (credit.PlanTitle, credit.Done, credit.Total));

        Assert.Empty(await query.HandleAsync(new GetClassStepCreditQuery(Me, [EnrollmentSubject.OfClient(Client)], Guid.NewGuid()), CancellationToken.None));
    }

    [Fact]
    public async Task ADisciplineCanBeNamedAndCleared_OnAStepThatExists_AndTheAttendanceFollowsIt()
    {
        var (path, enrollment) = Enrolled(null, null);
        var set = new SetStepDisciplineHandler(_paths, new FixedClock(Now));

        var step = path.Steps[0].Id;
        var named = await set.HandleAsync(new SetStepDisciplineCommand(PlanOwner.Studio(Tenant), path.Id, step, " vinyasa "), CancellationToken.None);
        Assert.Equal("vinyasa", named.Steps[0].DisciplineKey);
        Assert.Equal(1, await Handler().HandleAsync(Attended("vinyasa", Guid.NewGuid()), CancellationToken.None));
        Assert.True(enrollment.Progress[0].IsComplete);

        var cleared = await set.HandleAsync(new SetStepDisciplineCommand(PlanOwner.Studio(Tenant), path.Id, step, "  "), CancellationToken.None);
        Assert.Null(cleared.Steps[0].DisciplineKey);
        Assert.Equal(0, await Handler().HandleAsync(Attended("vinyasa", Guid.NewGuid()), CancellationToken.None));
    }

    [Fact]
    public async Task ADisciplineOnAStepThatIsNotInThePlan_IsRefused()
    {
        var (path, _) = Enrolled((string?)null);
        var set = new SetStepDisciplineHandler(_paths, new FixedClock(Now));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            set.HandleAsync(new SetStepDisciplineCommand(PlanOwner.Studio(Tenant), path.Id, StepId.New(), "vinyasa"), CancellationToken.None));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    // ─── D20-L2 (#7396): the hours of an Hours plan ──────────────────────────

    private (LearningPath Path, Enrollment Enrollment) EnrolledForHours(params string?[] disciplines)
    {
        var path = LearningPath.Create(PlanOwner.Studio(Tenant), "vinyasa", "Практика", Now, PathFormSpec.Hourly(2400));
        foreach (var (discipline, i) in disciplines.Select((d, i) => (d, i)))
            path.AddStep($"Step {i + 1}", null, isRequired: true, Now, discipline);
        path.Publish(Now);
        var enrollment = Enrollment.Enrol(path, EnrollmentSubject.OfClient(Client), Now);
        _paths.Add(path);
        _enrollments.AddAsync(enrollment, CancellationToken.None);
        return (path, enrollment);
    }

    private RecordHoursForAttendanceHandler HoursHandler() => new(_enrollments, _paths, new RecordEnrollmentHoursHandler(_enrollments, new FixedClock(Now)));

    private static RecordHoursForAttendanceCommand Hours(Guid occurrence, int minutes, params string[] disciplines) =>
        new(Me, [EnrollmentSubject.OfClient(Client)], disciplines, occurrence, minutes);

    [Fact]
    public async Task AClassOfAStepsDiscipline_AddsItsMinutesToAnHoursPlan()
    {
        var (_, enrollment) = EnrolledForHours("vinyasa");

        var recorded = await HoursHandler().HandleAsync(Hours(Guid.NewGuid(), 90, "vinyasa"), CancellationToken.None);

        Assert.Equal(1, recorded);
        Assert.Equal(90, enrollment.HoursMinutes);
    }

    [Fact]
    public async Task Hours_Count_EvenWhenNoStepIsWaitingForTheDiscipline()
    {
        var (_, enrollment) = EnrolledForHours("vinyasa", null);
        await Handler().HandleAsync(Attended("vinyasa", Guid.NewGuid()), CancellationToken.None);
        Assert.True(enrollment.Progress[0].IsComplete);

        await HoursHandler().HandleAsync(Hours(Guid.NewGuid(), 60, "vinyasa"), CancellationToken.None);

        Assert.Equal(60, enrollment.HoursMinutes);
    }

    [Fact]
    public async Task ACompletedEnrolment_KeepsCountingHours()
    {
        var (_, enrollment) = EnrolledForHours("vinyasa");
        var occurrence = Guid.NewGuid();
        await Handler().HandleAsync(Attended("vinyasa", occurrence), CancellationToken.None);
        // DEC-444: the step is done, the 40 h goal is not.
        Assert.Equal(EnrollmentStatus.Active, enrollment.Status);

        await HoursHandler().HandleAsync(Hours(occurrence, 1440, "vinyasa"), CancellationToken.None);
        await HoursHandler().HandleAsync(Hours(Guid.NewGuid(), 960, "vinyasa"), CancellationToken.None);
        Assert.Equal(EnrollmentStatus.Completed, enrollment.Status);

        await HoursHandler().HandleAsync(Hours(Guid.NewGuid(), 60, "vinyasa"), CancellationToken.None);

        Assert.Equal(2460, enrollment.HoursMinutes);
    }

    [Fact]
    public async Task ARedeliveredClass_AddsItsMinutesOnce()
    {
        var (_, enrollment) = EnrolledForHours("vinyasa");
        var occurrence = Guid.NewGuid();

        await HoursHandler().HandleAsync(Hours(occurrence, 90, "vinyasa"), CancellationToken.None);
        var again = await HoursHandler().HandleAsync(Hours(occurrence, 90, "vinyasa"), CancellationToken.None);

        Assert.Equal(0, again);
        Assert.Equal(90, enrollment.HoursMinutes);
    }

    [Fact]
    public async Task AClassOfAnotherDiscipline_AddsNothing()
    {
        var (_, enrollment) = EnrolledForHours("vinyasa");

        var recorded = await HoursHandler().HandleAsync(Hours(Guid.NewGuid(), 90, "violin"), CancellationToken.None);

        Assert.Equal(0, recorded);
        Assert.Equal(0, enrollment.HoursMinutes);
    }

    [Fact]
    public async Task ADisciplineMatches_IgnoringCase()
    {
        var (_, enrollment) = EnrolledForHours("Vinyasa");

        await HoursHandler().HandleAsync(Hours(Guid.NewGuid(), 45, "vinyasa"), CancellationToken.None);

        Assert.Equal(45, enrollment.HoursMinutes);
    }

    [Fact]
    public async Task APlanThatDoesNotCountHours_IsLeftAlone_AndAWithdrawnEnrolmentToo()
    {
        var (_, steps) = Enrolled("vinyasa");
        var (_, withdrawn) = EnrolledForHours("vinyasa");
        withdrawn.Withdraw(Now);

        var recorded = await HoursHandler().HandleAsync(Hours(Guid.NewGuid(), 90, "vinyasa"), CancellationToken.None);

        Assert.Equal(0, recorded);
        Assert.Equal(0, steps.HoursMinutes);
        Assert.Equal(0, withdrawn.HoursMinutes);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    [InlineData(Enrollment.MaxMinutesPerClass + 1)]
    public async Task AnUnusableDuration_CountsNothing_AndDoesNotThrow(int minutes)
    {
        var (_, enrollment) = EnrolledForHours("vinyasa");

        var recorded = await HoursHandler().HandleAsync(Hours(Guid.NewGuid(), minutes, "vinyasa"), CancellationToken.None);

        Assert.Equal(0, recorded);
        Assert.Equal(0, enrollment.HoursMinutes);
    }
}
