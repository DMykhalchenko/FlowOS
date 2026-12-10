// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.LearningPaths;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using ActSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// D20-L2 (#7396, DEC-246) — a sealed class adds its scheduled length to the hours of an Hours plan that names its discipline, fed the payload exactly as the
// outbox stores it: the slot id inside it is what finds the duration, and a payload read wrong would count nothing and say nothing.
public sealed class OccurrenceSealedPlanHoursTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 16, 18, 0, 0, TimeSpan.Zero);
    private static readonly TrustSubjectRef Host = TrustSubjectRef.From(PlatformActorId.New());
    private static readonly PlatformActorId StudentId = PlatformActorId.New();
    private static readonly PlanOwner Teacher = PlanOwner.Practitioner(PlatformActorId.New());

    private readonly IActOccurrenceRepository _occurrences = Substitute.For<IActOccurrenceRepository>();
    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly IClientRepository _clients = Substitute.For<IClientRepository>();
    private readonly List<Enrollment> _stored = [];
    private readonly List<LearningPath> _plans = [];

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }

    private Enrollment HoursPlan(string discipline)
    {
        var plan = LearningPath.Create(Teacher, "hours", "Практика", Now, PathFormSpec.Hourly(2400));
        plan.AddStep("Класи", null, null, isRequired: true, Now, discipline);
        plan.Publish(Now);
        var enrollment = Enrollment.Enrol(plan, EnrollmentSubject.OfActor(StudentId), Now);
        _plans.Add(plan);
        _stored.Add(enrollment);
        return enrollment;
    }

    // D52-J4: a step bound to a series closes only by a class of that series.
    private (LearningPath Plan, Enrollment Enrollment) SeriesStepPlan(string discipline, Guid series)
    {
        var plan = LearningPath.Create(Teacher, "steps", "Основи", Now);
        plan.AddStep("Сонячні вітання", null, null, isRequired: true, Now, discipline, series);
        plan.Publish(Now);
        var enrollment = Enrollment.Enrol(plan, EnrollmentSubject.OfActor(StudentId), Now);
        _plans.Add(plan);
        _stored.Add(enrollment);
        return (plan, enrollment);
    }

    private OutboxMessage SealedClass(string discipline, int minutes, Guid? series = null)
    {
        var occurrence = ActOccurrence.Open(null, ActSlotId.New(), Host, Now.AddHours(-1), discipline, practicedDisciplines: [discipline]);
        occurrence.RecordTeacherPresent(TrustSubjectRef.From(PlatformActorId.New()), Host);
        occurrence.RecordStudentPresent(TrustSubjectRef.From(StudentId), Host, CommitKind.Booked);
        occurrence.SealOnTimeout(new AlwaysAssembled());
        _occurrences.FindAsync(occurrence.Id, null, Arg.Any<CancellationToken>()).Returns(occurrence);

        var slot = ScheduleSlot.CreateHistoricalFixture(TenantId.New(), "Клас", new TimeRange(Now.AddHours(-2), Now.AddHours(-2).AddMinutes(minutes)), 10, discipline, null,
            recurrenceGroupId: series, eventType: series is null ? ScheduleEventType.Class : ScheduleEventType.Series);
        _slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns(slot);

        var sealedEvent = occurrence.DomainEvents.OfType<OccurrenceSealed>().Single();
        return OutboxMessage.For(null, typeof(OccurrenceSealed).FullName!, JsonSerializer.Serialize(sealedEvent), Now);
    }

    private Task Deliver(OutboxMessage message)
    {
        var enrollments = Substitute.For<IEnrollmentRepository>();
        enrollments.GetForSubjectsAsync(default!, default).ReturnsForAnyArgs(_ => Task.FromResult<IReadOnlyList<Enrollment>>(_stored));
        enrollments.FindAsync(default, default, default).ReturnsForAnyArgs(c => Task.FromResult(_stored.SingleOrDefault(e => e.Id == c.ArgAt<EnrollmentId>(0))));
        var paths = Substitute.For<ILearningPathRepository>();
        paths.FindAsync(default, default, default).ReturnsForAnyArgs(c => Task.FromResult(_plans.SingleOrDefault(p => p.Id == c.ArgAt<LearningPathId>(0))));
        _clients.GetByLinkedActorAcrossTenantsAsync(default, default).ReturnsForAnyArgs(Task.FromResult<IReadOnlyList<FlowOS.Modules.CRM.Domain.Aggregates.Client>>([]));

        var services = new ServiceCollection();
        services.AddSingleton(_occurrences);
        services.AddSingleton<GetActOccurrenceQueryHandler>();
        services.AddSingleton(_slots);
        services.AddSingleton(_clients);
        services.AddSingleton(enrollments);
        services.AddSingleton(paths);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<CompleteStepsForAttendanceHandler>();
        services.AddSingleton<RecordEnrollmentHoursHandler>();
        services.AddSingleton<RecordHoursForAttendanceHandler>();
        var factory = services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
        return new OccurrenceSealedPlanStepHandler(factory).HandleAsync(message, CancellationToken.None);
    }

    [Fact]
    public async Task ASealedClass_AddsItsScheduledMinutes_ToThePresentStudentsHoursPlan()
    {
        var enrollment = HoursPlan("yoga");

        await Deliver(SealedClass("yoga", 90));

        Assert.Equal(90, enrollment.HoursMinutes);
    }

    [Fact]
    public async Task ARedeliveredMessage_CountsTheClassOnce()
    {
        var enrollment = HoursPlan("yoga");
        var message = SealedClass("yoga", 60);

        await Deliver(message);
        await Deliver(message);

        Assert.Equal(60, enrollment.HoursMinutes);
    }

    [Fact]
    public async Task AClassOfAnotherDiscipline_AddsNothing()
    {
        var enrollment = HoursPlan("violin");

        await Deliver(SealedClass("yoga", 90));

        Assert.Equal(0, enrollment.HoursMinutes);
    }

    [Fact]
    public async Task ASlotThatCannotBeRead_AddsNothing_AndDoesNotThrow()
    {
        var enrollment = HoursPlan("yoga");
        var message = SealedClass("yoga", 90);
        _slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns((ScheduleSlot?)null);

        await Deliver(message);

        Assert.Equal(0, enrollment.HoursMinutes);
    }

    [Fact]
    public async Task AClassOfTheStepsSeries_ClosesTheStep()
    {
        var series = Guid.NewGuid();
        var (plan, enrollment) = SeriesStepPlan("yoga", series);

        await Deliver(SealedClass("yoga", 60, series));

        Assert.True(enrollment.Progress.Single(p => p.StepId == plan.Steps[0].Id).IsComplete);
    }

    // The control: the same discipline in another series, or in no series, leaves the step open — the series id read off the slot is what decides.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AClassOfTheSameDisciplineOutsideTheSeries_LeavesTheStepOpen(bool anotherSeries)
    {
        var (plan, enrollment) = SeriesStepPlan("yoga", Guid.NewGuid());

        await Deliver(SealedClass("yoga", 60, anotherSeries ? Guid.NewGuid() : null));

        Assert.False(enrollment.Progress.Single(p => p.StepId == plan.Steps[0].Id).IsComplete);
    }
}
