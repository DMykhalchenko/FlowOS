using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.LearningPaths.Application;

// #6305, DEC-146 (item 5 is DEC-154's) S2 — teacher authoring through the same handlers, and this module's merge step.
public class TeacherPlanHandlerTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly PlatformActorId Retired = PlatformActorId.From(Guid.NewGuid());
    private static readonly PlatformActorId Survivor = PlatformActorId.From(Guid.NewGuid());

    private static LearningPath PublishedPlan(PlanOwner owner, string slug = "breath")
    {
        var path = LearningPath.Create(owner, slug, "Breath daily", Now);
        path.AddStep("Full breath", null, null, isRequired: true, Now);
        path.Publish(Now);
        return path;
    }

    [Fact]
    public async Task CreateLearningPath_PractitionerOwner_HasNoTenant()
    {
        var repo = new FakeLearningPathRepository();

        await new CreateLearningPathHandler(repo).HandleAsync(
            new CreateLearningPathCommand(PlanOwner.Practitioner(Retired), "breath", "Breath daily"), CancellationToken.None);

        var created = Assert.Single(repo.All);
        Assert.Null(created.TenantId);
        Assert.Equal(PlanOwner.Practitioner(Retired), created.Owner);
    }

    [Fact]
    public async Task AddStep_ByAnotherTeacher_IsRefusedAsNotFound()
    {
        var plan = PublishedPlan(PlanOwner.Practitioner(Retired));
        var repo = new FakeLearningPathRepository(plan);
        var intruder = PlanOwner.Practitioner(PlatformActorId.From(Guid.NewGuid()));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new AddStepHandler(repo).HandleAsync(
            new AddStepCommand(intruder, plan.Id, "Sneaky", null, null, false), CancellationToken.None));

        Assert.Equal("learning_path.not_found", ex.Message);
        Assert.Single(plan.Steps);
    }

    [Fact]
    public async Task MoveOnMerge_MovesPlansAndEnrollmentSnapshots_AndReslugsACollision()
    {
        var clashing = PublishedPlan(PlanOwner.Practitioner(Retired), "breath");
        var distinct = PublishedPlan(PlanOwner.Practitioner(Retired), "posture");
        var survivorsOwn = PublishedPlan(PlanOwner.Practitioner(Survivor), "breath");
        var student = EnrollmentSubject.OfActor(PlatformActorId.From(Guid.NewGuid()));
        var enrolment = Enrollment.Enrol(clashing, student, Now);
        var paths = new FakeLearningPathRepository(clashing, distinct, survivorsOwn);
        var enrollments = new FakeEnrollmentRepository(enrolment);

        await new MoveLearningPathsOnMergeHandler(paths, enrollments).HandleAsync(
            new MoveLearningPathsOnMergeCommand(Survivor.Value, Retired.Value), CancellationToken.None);

        Assert.All(paths.All, p => Assert.Equal(PlanOwner.Practitioner(Survivor), p.Owner));
        Assert.Equal($"breath-{clashing.Id.Value.ToString("N")[..8]}", clashing.Slug);
        Assert.Equal("posture", distinct.Slug);
        Assert.Equal("breath", survivorsOwn.Slug);
        Assert.Equal(PlanOwner.Practitioner(Survivor), enrolment.PlanOwner);
    }

    [Fact]
    public async Task MoveOnMerge_SkipsAnActorEnrolment_TheSurvivorAlreadyHoldsActive()
    {
        var plan = PublishedPlan(PlanOwner.Practitioner(PlatformActorId.From(Guid.NewGuid())));
        var retiredEnrolment = Enrollment.Enrol(plan, EnrollmentSubject.OfActor(Retired), Now);
        var survivorEnrolment = Enrollment.Enrol(plan, EnrollmentSubject.OfActor(Survivor), Now);
        var enrollments = new FakeEnrollmentRepository(retiredEnrolment, survivorEnrolment);

        await new MoveLearningPathsOnMergeHandler(new FakeLearningPathRepository(plan), enrollments).HandleAsync(
            new MoveLearningPathsOnMergeCommand(Survivor.Value, Retired.Value), CancellationToken.None);

        Assert.Equal(EnrollmentSubject.OfActor(Retired), retiredEnrolment.Subject);
        Assert.Equal(EnrollmentSubject.OfActor(Survivor), survivorEnrolment.Subject);
    }

    [Fact]
    public async Task MoveOnMerge_SurvivorEnrolledInTheRetiredAccountsPlan_FollowsThePlanAndIsWithdrawn()
    {
        var plan = PublishedPlan(PlanOwner.Practitioner(Retired));
        var survivorInRetiredPlan = Enrollment.Enrol(plan, EnrollmentSubject.OfActor(Survivor), Now);

        await new MoveLearningPathsOnMergeHandler(new FakeLearningPathRepository(plan), new FakeEnrollmentRepository(survivorInRetiredPlan))
            .HandleAsync(new MoveLearningPathsOnMergeCommand(Survivor.Value, Retired.Value), CancellationToken.None);

        Assert.Equal(PlanOwner.Practitioner(Survivor), plan.Owner);
        Assert.Equal(PlanOwner.Practitioner(Survivor), survivorInRetiredPlan.PlanOwner);
        Assert.Equal(EnrollmentStatus.Withdrawn, survivorInRetiredPlan.Status);
    }

    [Fact]
    public async Task MoveOnMerge_ReslugOfAMaximumLengthSlug_StaysWithinTheColumn()
    {
        var longSlug = new string('a', 200);
        var retiredPlan = PublishedPlan(PlanOwner.Practitioner(Retired), longSlug);
        var survivorsPlan = PublishedPlan(PlanOwner.Practitioner(Survivor), longSlug);

        await new MoveLearningPathsOnMergeHandler(new FakeLearningPathRepository(retiredPlan, survivorsPlan), new FakeEnrollmentRepository())
            .HandleAsync(new MoveLearningPathsOnMergeCommand(Survivor.Value, Retired.Value), CancellationToken.None);

        Assert.Equal(200, retiredPlan.Slug.Length);
        Assert.EndsWith($"-{retiredPlan.Id.Value.ToString("N")[..8]}", retiredPlan.Slug);
    }

    [Fact]
    public async Task MoveOnMerge_Redelivered_IsANoOp()
    {
        var plan = PublishedPlan(PlanOwner.Practitioner(Retired));
        var paths = new FakeLearningPathRepository(plan);
        var handler = new MoveLearningPathsOnMergeHandler(paths, new FakeEnrollmentRepository());
        var command = new MoveLearningPathsOnMergeCommand(Survivor.Value, Retired.Value);

        await handler.HandleAsync(command, CancellationToken.None);
        var eventsAfterFirst = plan.DomainEvents.Count;
        await handler.HandleAsync(command, CancellationToken.None);

        Assert.Equal(eventsAfterFirst, plan.DomainEvents.Count);
        Assert.Equal("breath", plan.Slug);
    }
}
