using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Gamification.Application.Ports;
using FlowOS.Modules.LearningPaths.Domain.Events;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Web.Gamification;
using Xunit;

namespace FlowOS.Tests.Component;

// #6533 — LearningPaths.Infrastructure's GamificationPointsAdapter/IPointsPort indirection is gone; these
// three web-host outbox handlers are what now awards points for StudentEnrolled/StepCompleted/
// EnrollmentCompleted. Payloads are produced by SERIALIZING THE REAL DOMAIN EVENT (never hand-written
// JSON), matching AddEventParticipantOnVenuelessBookingConfirmedHandlerTests' own discipline.
public sealed class LearningPathsPointsHandlersTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PlanOwner StudioOwner = PlanOwner.Studio(Tenant);
    private static readonly Guid Client = Guid.NewGuid();
    private static readonly LearningPathId Path = LearningPathId.New();
    private static readonly EnrollmentId Enrollment = EnrollmentId.New();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public async Task StudentEnrolled_StudioPlan_AwardsTenPoints()
    {
        var points = new RecordingPoints();
        var handler = new PointsOnStudentEnrolledHandler(points);

        await handler.HandleAsync(MessageFor(new StudentEnrolled(
            Tenant, StudioOwner, Enrollment, Path, EnrollmentSubject.OfClient(Client), Now)), CancellationToken.None);

        Assert.Equal(1, points.Awards);
        Assert.Equal(10, points.TotalPoints);
        Assert.Equal($"enrolled:{Enrollment.Value}", Assert.Single(points.CorrelationKeys));
    }

    [Fact]
    public async Task StudentEnrolled_TeacherPlan_AwardsNothing()
    {
        // DEC-146 rule 5 — a teacher-plan enrolment carries no TenantId; Gamification is tenant-scoped.
        var teacher = PlanOwner.Practitioner(PlatformActorId.From(Guid.NewGuid()));
        var actor = EnrollmentSubject.OfActor(PlatformActorId.From(Guid.NewGuid()));
        var points = new RecordingPoints();
        var handler = new PointsOnStudentEnrolledHandler(points);

        await handler.HandleAsync(MessageFor(new StudentEnrolled(
            null, teacher, Enrollment, Path, actor, Now)), CancellationToken.None);

        Assert.Equal(0, points.Awards);
    }

    [Fact]
    public async Task StepCompleted_StudioPlan_AwardsFivePoints()
    {
        var stepId = StepId.New();
        var points = new RecordingPoints();
        var handler = new PointsOnStepCompletedHandler(points);

        await handler.HandleAsync(MessageFor(new StepCompleted(
            Tenant, StudioOwner, Enrollment, Path, EnrollmentSubject.OfClient(Client), stepId, Now)), CancellationToken.None);

        Assert.Equal(1, points.Awards);
        Assert.Equal(5, points.TotalPoints);
        Assert.Equal($"step:{Enrollment.Value}:{stepId.Value}", Assert.Single(points.CorrelationKeys));
    }

    [Fact]
    public async Task StepCompleted_TeacherPlan_AwardsNothing()
    {
        var teacher = PlanOwner.Practitioner(PlatformActorId.From(Guid.NewGuid()));
        var actor = EnrollmentSubject.OfActor(PlatformActorId.From(Guid.NewGuid()));
        var points = new RecordingPoints();
        var handler = new PointsOnStepCompletedHandler(points);

        await handler.HandleAsync(MessageFor(new StepCompleted(
            null, teacher, Enrollment, Path, actor, StepId.New(), Now)), CancellationToken.None);

        Assert.Equal(0, points.Awards);
    }

    [Fact]
    public async Task EnrollmentCompleted_StudioPlan_AwardsFiftyPoints()
    {
        var points = new RecordingPoints();
        var handler = new PointsOnEnrollmentCompletedHandler(points);

        await handler.HandleAsync(MessageFor(new EnrollmentCompleted(
            Tenant, StudioOwner, Enrollment, Path, EnrollmentSubject.OfClient(Client), Now)), CancellationToken.None);

        Assert.Equal(1, points.Awards);
        Assert.Equal(50, points.TotalPoints);
        Assert.Equal($"completed:{Enrollment.Value}", Assert.Single(points.CorrelationKeys));
    }

    [Fact]
    public async Task EnrollmentCompleted_TeacherPlan_AwardsNothing()
    {
        var teacher = PlanOwner.Practitioner(PlatformActorId.From(Guid.NewGuid()));
        var actor = EnrollmentSubject.OfActor(PlatformActorId.From(Guid.NewGuid()));
        var points = new RecordingPoints();
        var handler = new PointsOnEnrollmentCompletedHandler(points);

        await handler.HandleAsync(MessageFor(new EnrollmentCompleted(
            null, teacher, Enrollment, Path, actor, Now)), CancellationToken.None);

        Assert.Equal(0, points.Awards);
    }

    // #5246 — regression for the bug found in GamificationPointsAdapter: a fixed correlation label
    // collides with every other award under the same tenant (Gamification enforces a (TenantId, Source)
    // UNIQUE constraint). Two different enrollments completing the same step must carry distinct keys.
    [Fact]
    public async Task StepCompleted_TwoDifferentEnrollments_UseDistinctCorrelationKeys()
    {
        var stepId = StepId.New();
        var otherEnrollment = EnrollmentId.New();
        var points = new RecordingPoints();
        var handler = new PointsOnStepCompletedHandler(points);

        await handler.HandleAsync(MessageFor(new StepCompleted(
            Tenant, StudioOwner, Enrollment, Path, EnrollmentSubject.OfClient(Client), stepId, Now)), CancellationToken.None);
        await handler.HandleAsync(MessageFor(new StepCompleted(
            Tenant, StudioOwner, otherEnrollment, Path, EnrollmentSubject.OfClient(Guid.NewGuid()), stepId, Now)), CancellationToken.None);

        Assert.Equal(2, points.Awards);
        Assert.Equal(2, points.CorrelationKeys.Distinct().Count());
    }

    private static OutboxMessage MessageFor(StudentEnrolled ev) =>
        OutboxMessage.For(ev.TenantId, typeof(StudentEnrolled).FullName!, JsonSerializer.Serialize(ev), ev.OccurredAt);

    private static OutboxMessage MessageFor(StepCompleted ev) =>
        OutboxMessage.For(ev.TenantId, typeof(StepCompleted).FullName!, JsonSerializer.Serialize(ev), ev.OccurredAt);

    private static OutboxMessage MessageFor(EnrollmentCompleted ev) =>
        OutboxMessage.For(ev.TenantId, typeof(EnrollmentCompleted).FullName!, JsonSerializer.Serialize(ev), ev.OccurredAt);

    private sealed class RecordingPoints : IPointsAwardPort
    {
        public int Awards { get; private set; }
        public int TotalPoints { get; private set; }
        public List<string> CorrelationKeys { get; } = [];

        public Task AwardAsync(TenantId tenantId, Guid clientId, int points, string source, string reason, CancellationToken cancellationToken)
        {
            Awards++;
            TotalPoints += points;
            CorrelationKeys.Add(source);
            return Task.CompletedTask;
        }
    }
}
