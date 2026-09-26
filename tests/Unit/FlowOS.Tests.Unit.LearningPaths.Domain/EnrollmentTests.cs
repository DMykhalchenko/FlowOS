using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.Events;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.LearningPaths.Domain;

public class EnrollmentTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly Guid Client = Guid.NewGuid();
    private static readonly EnrollmentSubject ClientSubject = EnrollmentSubject.OfClient(Client);
    private static readonly DateTimeOffset Now = new(2026, 6, 10, 12, 0, 0, TimeSpan.Zero);

    private static LearningPath Published(PlanOwner owner, params bool[] required)
    {
        var path = LearningPath.Create(owner, "path", "Path", Now);
        for (var i = 0; i < required.Length; i++)
            path.AddStep($"Step {i + 1}", null, null, required[i], Now);
        path.Publish(Now);
        return path;
    }

    private static LearningPath TwoRequiredSteps(TenantId? tenant = null)
        => Published(PlanOwner.Studio(tenant ?? Tenant), true, true);

    private static LearningPath OneRequiredOneOptional()
        => Published(PlanOwner.Studio(Tenant), true, false);

    [Fact]
    public void Enrol_CreatesActiveEnrollment_WithProgressForAllSteps()
    {
        var path = TwoRequiredSteps();

        var enrollment = Enrollment.Enrol(path, ClientSubject, Now);

        Assert.Equal(EnrollmentStatus.Active, enrollment.Status);
        Assert.Equal(2, enrollment.Progress.Count);
        Assert.Equal(Tenant, enrollment.TenantId);
        Assert.Equal(path.Id, enrollment.LearningPathId);
        Assert.Equal(Client, enrollment.ClientId);
        Assert.Equal(PlanOwner.Studio(Tenant), enrollment.PlanOwner);
        Assert.Equal(Now, enrollment.EnrolledAt);
        Assert.Null(enrollment.CompletedAt);
    }

    [Fact]
    public void Enrol_RaisesStudentEnrolledEvent()
    {
        var enrollment = Enrollment.Enrol(TwoRequiredSteps(), ClientSubject, Now);

        var ev = Assert.Single(enrollment.DomainEvents.OfType<StudentEnrolled>());
        Assert.Equal(Tenant, ev.TenantId);
        Assert.Equal(PlanOwner.Studio(Tenant), ev.PlanOwner);
        Assert.Equal(ClientSubject, ev.Subject);
    }

    [Fact]
    public void Enrol_DraftPath_Throws()
    {
        var draft = LearningPath.Create(PlanOwner.Studio(Tenant), "path", "Path", Now);
        draft.AddStep("Step 1", null, null, isRequired: true, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => Enrollment.Enrol(draft, ClientSubject, Now));
        Assert.Equal("enrollment.path_not_published", ex.Message);
    }

    [Fact]
    public void Enrol_ArchivedPath_Throws()
    {
        var path = TwoRequiredSteps();
        path.Archive(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => Enrollment.Enrol(path, ClientSubject, Now));
        Assert.Equal("enrollment.path_not_published", ex.Message);
    }

    [Fact]
    public void Enrol_PlatformActorIntoStudioPlan_Throws()
    {
        var actor = EnrollmentSubject.OfActor(PlatformActorId.From(Guid.NewGuid()));

        var ex = Assert.Throws<InvalidOperationException>(() => Enrollment.Enrol(TwoRequiredSteps(), actor, Now));
        Assert.Equal("enrollment.subject_kind_mismatch", ex.Message);
    }

    [Fact]
    public void Enrol_ClientIntoTeacherPlan_Throws()
    {
        var teacherPlan = Published(PlanOwner.Practitioner(PlatformActorId.From(Guid.NewGuid())), true);

        var ex = Assert.Throws<InvalidOperationException>(() => Enrollment.Enrol(teacherPlan, ClientSubject, Now));
        Assert.Equal("enrollment.subject_kind_mismatch", ex.Message);
    }

    [Fact]
    public void Enrol_TeacherIntoOwnPlan_Throws()
    {
        var teacher = PlatformActorId.From(Guid.NewGuid());
        var teacherPlan = Published(PlanOwner.Practitioner(teacher), true);

        var ex = Assert.Throws<InvalidOperationException>(
            () => Enrollment.Enrol(teacherPlan, EnrollmentSubject.OfActor(teacher), Now));
        Assert.Equal("enrollment.cannot_enrol_in_own_plan", ex.Message);
    }

    [Fact]
    public void Enrol_ActorIntoTeacherPlan_HasNoTenant_AndSnapshotsTheOwner()
    {
        var owner = PlanOwner.Practitioner(PlatformActorId.From(Guid.NewGuid()));
        var student = EnrollmentSubject.OfActor(PlatformActorId.From(Guid.NewGuid()));

        var enrollment = Enrollment.Enrol(Published(owner, true), student, Now);

        Assert.Null(enrollment.TenantId);
        Assert.Equal(owner, enrollment.PlanOwner);
        Assert.Equal(student, enrollment.Subject);
        var ev = Assert.Single(enrollment.DomainEvents.OfType<StudentEnrolled>());
        Assert.Null(ev.TenantId);
    }

    [Fact]
    public void ClientId_OnAnActorSubject_Throws_RatherThanReturningAnIdOfTheWrongKind()
    {
        var owner = PlanOwner.Practitioner(PlatformActorId.From(Guid.NewGuid()));
        var enrollment = Enrollment.Enrol(
            Published(owner, true), EnrollmentSubject.OfActor(PlatformActorId.From(Guid.NewGuid())), Now);

        var ex = Assert.Throws<InvalidOperationException>(() => enrollment.ClientId);
        Assert.Equal("enrollment.client_id_not_applicable_for_platform_subject", ex.Message);
    }

    [Fact]
    public void MarkStepComplete_MarksStep_AndRaisesStepCompletedEvent()
    {
        var path = TwoRequiredSteps();
        var enrollment = Enrollment.Enrol(path, ClientSubject, Now);
        var stepId = path.Steps[0].Id;

        enrollment.MarkStepComplete(stepId, Now);

        var progress = enrollment.Progress.First(p => p.StepId == stepId);
        Assert.True(progress.IsComplete);
        Assert.Equal(Now, progress.CompletedAt);
        Assert.Contains(enrollment.DomainEvents, e => e is StepCompleted sc && sc.StepId == stepId);
    }

    [Fact]
    public void MarkStepComplete_IsIdempotentOnRepeat()
    {
        var path = TwoRequiredSteps();
        var enrollment = Enrollment.Enrol(path, ClientSubject, Now);
        var stepId = path.Steps[0].Id;

        enrollment.MarkStepComplete(stepId, Now);
        var eventsAfterFirst = enrollment.DomainEvents.Count;
        enrollment.MarkStepComplete(stepId, Now);

        Assert.Equal(eventsAfterFirst, enrollment.DomainEvents.Count);
    }

    [Fact]
    public void MarkStepComplete_WhenWithdrawn_Throws()
    {
        var path = TwoRequiredSteps();
        var enrollment = Enrollment.Enrol(path, ClientSubject, Now);
        enrollment.Withdraw(Now);

        var ex = Assert.Throws<InvalidOperationException>(
            () => enrollment.MarkStepComplete(path.Steps[0].Id, Now));
        Assert.Equal("enrollment.not_active", ex.Message);
    }

    [Fact]
    public void MarkStepComplete_UnknownStep_Throws()
    {
        var enrollment = Enrollment.Enrol(TwoRequiredSteps(), ClientSubject, Now);

        var ex = Assert.Throws<InvalidOperationException>(
            () => enrollment.MarkStepComplete(StepId.New(), Now));
        Assert.Equal("enrollment.step_not_in_path", ex.Message);
    }

    [Fact]
    public void MarkStepComplete_AllRequiredSteps_TransitionsToCompleted_AndRaisesEnrollmentCompleted()
    {
        var path = TwoRequiredSteps();
        var enrollment = Enrollment.Enrol(path, ClientSubject, Now);

        enrollment.MarkStepComplete(path.Steps[0].Id, Now);
        enrollment.MarkStepComplete(path.Steps[1].Id, Now);

        Assert.Equal(EnrollmentStatus.Completed, enrollment.Status);
        Assert.Equal(Now, enrollment.CompletedAt);
        Assert.Contains(enrollment.DomainEvents, e => e is EnrollmentCompleted);
    }

    [Fact]
    public void MarkStepComplete_OptionalRemainingAfterAllRequired_TransitionsToCompleted()
    {
        var path = OneRequiredOneOptional();
        var enrollment = Enrollment.Enrol(path, ClientSubject, Now);
        var requiredStep = path.Steps.First(s => s.IsRequired);

        enrollment.MarkStepComplete(requiredStep.Id, Now);

        Assert.Equal(EnrollmentStatus.Completed, enrollment.Status);
    }

    [Fact]
    public void Withdraw_SetsWithdrawnStatus_AndRaisesEvent()
    {
        var enrollment = Enrollment.Enrol(TwoRequiredSteps(), ClientSubject, Now);

        enrollment.Withdraw(Now);

        Assert.Equal(EnrollmentStatus.Withdrawn, enrollment.Status);
        var ev = Assert.Single(enrollment.DomainEvents.OfType<EnrollmentWithdrawn>());
        Assert.Equal(Tenant, ev.TenantId);
        Assert.Equal(ClientSubject, ev.Subject);
    }

    [Fact]
    public void Withdraw_WhenCompleted_Throws()
    {
        var path = TwoRequiredSteps();
        var enrollment = Enrollment.Enrol(path, ClientSubject, Now);
        enrollment.MarkStepComplete(path.Steps[0].Id, Now);
        enrollment.MarkStepComplete(path.Steps[1].Id, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => enrollment.Withdraw(Now));
        Assert.Equal("enrollment.not_active", ex.Message);
    }

    [Fact]
    public void TenantId_IsolationPreserved()
    {
        var tenant1 = TenantId.New();
        var tenant2 = TenantId.New();
        var e1 = Enrollment.Enrol(TwoRequiredSteps(tenant1), ClientSubject, Now);
        var e2 = Enrollment.Enrol(TwoRequiredSteps(tenant2), ClientSubject, Now);

        Assert.NotEqual(e1.TenantId, e2.TenantId);
        Assert.Equal(tenant1, e1.TenantId);
        Assert.Equal(tenant2, e2.TenantId);
    }
}
