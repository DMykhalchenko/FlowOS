using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.Events;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.LearningPaths.Domain;

public class EnrollmentTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly LearningPathId PathId = LearningPathId.New();
    private static readonly Guid Client = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 6, 10, 12, 0, 0, TimeSpan.Zero);

    private static IReadOnlyList<PathStep> TwoRequiredSteps()
    {
        var path = LearningPath.Create(Tenant, "path", "Path", Now);
        path.AddStep("Step 1", null, null, isRequired: true, Now);
        path.AddStep("Step 2", null, null, isRequired: true, Now);
        return path.Steps;
    }

    private static IReadOnlyList<PathStep> OneRequiredOneOptional()
    {
        var path = LearningPath.Create(Tenant, "path", "Path", Now);
        path.AddStep("Required", null, null, isRequired: true, Now);
        path.AddStep("Optional", null, null, isRequired: false, Now);
        return path.Steps;
    }

    [Fact]
    public void Enrol_CreatesActiveEnrollment_WithProgressForAllSteps()
    {
        var steps = TwoRequiredSteps();

        var enrollment = Enrollment.Enrol(Tenant, PathId, Client, steps, Now);

        Assert.Equal(EnrollmentStatus.Active, enrollment.Status);
        Assert.Equal(2, enrollment.Progress.Count);
        Assert.Equal(Tenant, enrollment.TenantId);
        Assert.Equal(PathId, enrollment.LearningPathId);
        Assert.Equal(Client, enrollment.ClientId);
        Assert.Equal(Now, enrollment.EnrolledAt);
        Assert.Null(enrollment.CompletedAt);
    }

    [Fact]
    public void Enrol_RaisesStudentEnrolledEvent()
    {
        var enrollment = Enrollment.Enrol(Tenant, PathId, Client, TwoRequiredSteps(), Now);

        var ev = Assert.Single(enrollment.DomainEvents.OfType<StudentEnrolled>());
        Assert.Equal(Tenant, ev.TenantId);
        Assert.Equal(Client, ev.ClientId);
    }

    [Fact]
    public void MarkStepComplete_MarksStep_AndRaisesStepCompletedEvent()
    {
        var steps = TwoRequiredSteps();
        var enrollment = Enrollment.Enrol(Tenant, PathId, Client, steps, Now);
        var stepId = steps[0].Id;

        enrollment.MarkStepComplete(stepId, Now);

        var progress = enrollment.Progress.First(p => p.StepId == stepId);
        Assert.True(progress.IsComplete);
        Assert.Equal(Now, progress.CompletedAt);
        Assert.Contains(enrollment.DomainEvents, e => e is StepCompleted sc && sc.StepId == stepId);
    }

    [Fact]
    public void MarkStepComplete_IsIdempotentOnRepeat()
    {
        var steps = TwoRequiredSteps();
        var enrollment = Enrollment.Enrol(Tenant, PathId, Client, steps, Now);
        var stepId = steps[0].Id;

        enrollment.MarkStepComplete(stepId, Now);
        var eventsAfterFirst = enrollment.DomainEvents.Count;
        enrollment.MarkStepComplete(stepId, Now);

        Assert.Equal(eventsAfterFirst, enrollment.DomainEvents.Count);
    }

    [Fact]
    public void MarkStepComplete_WhenWithdrawn_Throws()
    {
        var steps = TwoRequiredSteps();
        var enrollment = Enrollment.Enrol(Tenant, PathId, Client, steps, Now);
        enrollment.Withdraw(Now);

        var ex = Assert.Throws<InvalidOperationException>(
            () => enrollment.MarkStepComplete(steps[0].Id, Now));
        Assert.Equal("enrollment.not_active", ex.Message);
    }

    [Fact]
    public void MarkStepComplete_UnknownStep_Throws()
    {
        var enrollment = Enrollment.Enrol(Tenant, PathId, Client, TwoRequiredSteps(), Now);

        var ex = Assert.Throws<InvalidOperationException>(
            () => enrollment.MarkStepComplete(StepId.New(), Now));
        Assert.Equal("enrollment.step_not_in_path", ex.Message);
    }

    [Fact]
    public void MarkStepComplete_AllRequiredSteps_TransitionsToCompleted_AndRaisesEnrollmentCompleted()
    {
        var steps = TwoRequiredSteps();
        var enrollment = Enrollment.Enrol(Tenant, PathId, Client, steps, Now);

        enrollment.MarkStepComplete(steps[0].Id, Now);
        enrollment.MarkStepComplete(steps[1].Id, Now);

        Assert.Equal(EnrollmentStatus.Completed, enrollment.Status);
        Assert.Equal(Now, enrollment.CompletedAt);
        Assert.Contains(enrollment.DomainEvents, e => e is EnrollmentCompleted);
    }

    [Fact]
    public void MarkStepComplete_OptionalRemainingAfterAllRequired_TransitionsToCompleted()
    {
        var steps = OneRequiredOneOptional();
        var enrollment = Enrollment.Enrol(Tenant, PathId, Client, steps, Now);
        var requiredStep = steps.First(s => s.IsRequired);

        enrollment.MarkStepComplete(requiredStep.Id, Now);

        Assert.Equal(EnrollmentStatus.Completed, enrollment.Status);
    }

    [Fact]
    public void Withdraw_SetsWithdrawnStatus_AndRaisesEvent()
    {
        var enrollment = Enrollment.Enrol(Tenant, PathId, Client, TwoRequiredSteps(), Now);

        enrollment.Withdraw(Now);

        Assert.Equal(EnrollmentStatus.Withdrawn, enrollment.Status);
        var ev = Assert.Single(enrollment.DomainEvents.OfType<EnrollmentWithdrawn>());
        Assert.Equal(Tenant, ev.TenantId);
        Assert.Equal(Client, ev.ClientId);
    }

    [Fact]
    public void Withdraw_WhenCompleted_Throws()
    {
        var steps = TwoRequiredSteps();
        var enrollment = Enrollment.Enrol(Tenant, PathId, Client, steps, Now);
        enrollment.MarkStepComplete(steps[0].Id, Now);
        enrollment.MarkStepComplete(steps[1].Id, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => enrollment.Withdraw(Now));
        Assert.Equal("enrollment.not_active", ex.Message);
    }

    [Fact]
    public void TenantId_IsolationPreserved()
    {
        var tenant1 = TenantId.New();
        var tenant2 = TenantId.New();
        var e1 = Enrollment.Enrol(tenant1, PathId, Client, TwoRequiredSteps(), Now);
        var e2 = Enrollment.Enrol(tenant2, PathId, Client, TwoRequiredSteps(), Now);

        Assert.NotEqual(e1.TenantId, e2.TenantId);
        Assert.Equal(tenant1, e1.TenantId);
        Assert.Equal(tenant2, e2.TenantId);
    }
}
