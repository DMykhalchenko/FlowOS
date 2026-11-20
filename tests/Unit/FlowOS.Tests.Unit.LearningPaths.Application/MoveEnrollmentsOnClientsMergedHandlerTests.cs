using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.Events;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.LearningPaths.Application;

// #7486 / DEC-277 item 5 — this module's step of the host's merge of two clients: every enrolment of the retired client in a plan of THIS studio moves
// onto the survivor; when the survivor is already Active in the same plan, the retired one is closed on the retired client (the owner's rule of 20.11) — and only after the points moved.
public sealed class MoveEnrollmentsOnClientsMergedHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly Guid SurvivorId = Guid.NewGuid();
    private static readonly Guid RetiredId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static LearningPath PublishedPath(TenantId tenant, string slug = "path")
    {
        var path = LearningPath.Create(PlanOwner.Studio(tenant), slug, "Path", Now);
        path.AddStep("Step 1", null, null, isRequired: true, Now);
        path.AddStep("Step 2", null, null, isRequired: true, Now);
        path.Publish(Now);
        return path;
    }

    private static MoveEnrollmentsOnClientsMergedCommand Merge(TenantId tenant) => new(tenant, SurvivorId, RetiredId);

    [Fact]
    public async Task AnEnrolmentOfTheRetiredClient_MovesOntoTheSurvivor_WithItsProgress()
    {
        var path = PublishedPath(Tenant);
        var enrollment = Enrollment.Enrol(path, EnrollmentSubject.OfClient(RetiredId), Now);
        enrollment.MarkStepComplete(path.Steps[0].Id, Now);
        var repository = new FakeEnrollmentRepository(enrollment);

        var result = await new MoveEnrollmentsOnClientsMergedHandler(repository, new FixedClock()).HandleAsync(Merge(Tenant), CancellationToken.None);

        Assert.Equal(new MoveEnrollmentsOnClientsMergedResult(1, 0), result);
        Assert.Equal(EnrollmentSubject.OfClient(SurvivorId), enrollment.Subject);
        Assert.Equal(EnrollmentStatus.Active, enrollment.Status);
        Assert.Equal(2, enrollment.Progress.Count);
        Assert.Single(enrollment.Progress, p => p.IsComplete);
        Assert.Single(enrollment.DomainEvents.OfType<EnrollmentMovedOnClientMerge>());
    }

    [Fact]
    public async Task WhenTheSurvivorIsAlreadyActiveInThePlan_TheRetiredEnrolmentIsClosedOnTheRetiredClient_NotMoved()
    {
        var path = PublishedPath(Tenant);
        var theirs = Enrollment.Enrol(path, EnrollmentSubject.OfClient(SurvivorId), Now);
        var retired = Enrollment.Enrol(path, EnrollmentSubject.OfClient(RetiredId), Now);
        var repository = new FakeEnrollmentRepository(theirs, retired);

        var result = await new MoveEnrollmentsOnClientsMergedHandler(repository, new FixedClock()).HandleAsync(Merge(Tenant), CancellationToken.None);

        Assert.Equal(new MoveEnrollmentsOnClientsMergedResult(0, 1), result);
        Assert.Equal(EnrollmentStatus.Active, theirs.Status);
        Assert.Equal(EnrollmentStatus.Withdrawn, retired.Status);
        // Not moved: the withdrawal event names the subject at the moment it is raised, and its consumer gives back the points under THAT subject. Withdrawn while still the
        // retired client's, it names the retired client — where the points no longer are (the gamification step ran first) — so the person keeps them.
        Assert.Equal(EnrollmentSubject.OfClient(RetiredId), retired.Subject);
        var withdrawn = Assert.Single(retired.DomainEvents.OfType<EnrollmentWithdrawn>());
        Assert.Equal(EnrollmentSubject.OfClient(RetiredId), withdrawn.Subject);
    }

    // A redelivery finds the closed duplicate (no longer Active) and moves it as history; the event it raised has already named the retired client.
    [Fact]
    public async Task ARedelivery_MovesTheAlreadyClosedDuplicateAsHistory_AndClosesNothingTwice()
    {
        var path = PublishedPath(Tenant);
        var theirs = Enrollment.Enrol(path, EnrollmentSubject.OfClient(SurvivorId), Now);
        var retired = Enrollment.Enrol(path, EnrollmentSubject.OfClient(RetiredId), Now);
        var handler = new MoveEnrollmentsOnClientsMergedHandler(new FakeEnrollmentRepository(theirs, retired), new FixedClock());

        await handler.HandleAsync(Merge(Tenant), CancellationToken.None);
        var second = await handler.HandleAsync(Merge(Tenant), CancellationToken.None);

        Assert.Equal(new MoveEnrollmentsOnClientsMergedResult(1, 0), second);
        Assert.Single(retired.DomainEvents.OfType<EnrollmentWithdrawn>());
        Assert.Equal(EnrollmentSubject.OfClient(SurvivorId), retired.Subject);
    }

    [Fact]
    public async Task AnEnrolmentOfAnotherStudio_OrAnActorWhoSharesTheGuid_IsNotReached()
    {
        var other = TenantId.New();
        var foreign = Enrollment.Enrol(PublishedPath(other), EnrollmentSubject.OfClient(RetiredId), Now);
        var teacherPath = LearningPath.Create(PlanOwner.Practitioner(PlatformActorId.New()), "plan", "Plan", Now);
        teacherPath.AddStep("Step 1", null, null, isRequired: true, Now);
        teacherPath.Publish(Now);
        var actor = Enrollment.Enrol(teacherPath, EnrollmentSubject.OfActor(PlatformActorId.From(RetiredId)), Now);
        var repository = new FakeEnrollmentRepository(foreign, actor);

        var result = await new MoveEnrollmentsOnClientsMergedHandler(repository, new FixedClock()).HandleAsync(Merge(Tenant), CancellationToken.None);

        Assert.Equal(new MoveEnrollmentsOnClientsMergedResult(0, 0), result);
        Assert.Equal(EnrollmentSubject.OfClient(RetiredId), foreign.Subject);
        Assert.Equal(EnrollmentSubject.OfActor(PlatformActorId.From(RetiredId)), actor.Subject);
    }

    [Fact]
    public async Task CalledTwice_TheSecondRunFindsNothingLeft()
    {
        var enrollment = Enrollment.Enrol(PublishedPath(Tenant), EnrollmentSubject.OfClient(RetiredId), Now);
        var handler = new MoveEnrollmentsOnClientsMergedHandler(new FakeEnrollmentRepository(enrollment), new FixedClock());

        Assert.Equal(new MoveEnrollmentsOnClientsMergedResult(1, 0), await handler.HandleAsync(Merge(Tenant), CancellationToken.None));
        Assert.Equal(new MoveEnrollmentsOnClientsMergedResult(0, 0), await handler.HandleAsync(Merge(Tenant), CancellationToken.None));
    }
}
