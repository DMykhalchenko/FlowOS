using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.Events;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.LearningPaths.Domain;

public class LearningPathTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 6, 9, 12, 0, 0, TimeSpan.Zero);

    private static LearningPath NewDraft()
        => LearningPath.Create(PlanOwner.Studio(Tenant), "intro-yoga", "Intro to Yoga", Now);

    private static LearningPath DraftWithStep()
    {
        var path = NewDraft();
        path.AddStep("Lesson 1", null, null, isRequired: true, Now);
        return path;
    }

    [Fact]
    public void Create_StartsAsDraft_AndRaisesCreatedEvent()
    {
        var path = NewDraft();

        Assert.Equal(LearningPathStatus.Draft, path.Status);
        Assert.Null(path.PublishedAt);
        Assert.Equal(Tenant, path.TenantId);
        Assert.Equal("intro-yoga", path.Slug);
        Assert.Contains(path.DomainEvents, e => e is LearningPathCreated);
    }

    [Fact]
    public void Create_NormalizesSlugToLower()
    {
        var path = LearningPath.Create(PlanOwner.Studio(Tenant), "Intro-Yoga", "Title", Now);

        Assert.Equal("intro-yoga", path.Slug);
    }

    [Fact]
    public void AddStep_AppendsStepWithCorrectOrder()
    {
        var path = NewDraft();

        var step1 = path.AddStep("Step 1", null, null, isRequired: true, Now);
        var step2 = path.AddStep("Step 2", null, null, isRequired: false, Now);

        Assert.Equal(2, path.Steps.Count);
        Assert.Equal(1, step1.Order);
        Assert.Equal(2, step2.Order);
        Assert.Contains(path.DomainEvents, e => e is LearningPathStepAdded);
    }

    [Fact]
    public void ReorderSteps_ChangesStepOrder()
    {
        var path = NewDraft();
        var s1 = path.AddStep("A", null, null, true, Now);
        var s2 = path.AddStep("B", null, null, true, Now);

        path.ReorderSteps([s2.Id.Value, s1.Id.Value], Now);

        Assert.Equal(1, path.Steps.First(s => s.Id == s2.Id).Order);
        Assert.Equal(2, path.Steps.First(s => s.Id == s1.Id).Order);
        Assert.Contains(path.DomainEvents, e => e is LearningPathStepsReordered);
    }

    [Fact]
    public void ReorderSteps_WithWrongCount_Throws()
    {
        var path = DraftWithStep();

        var ex = Assert.Throws<InvalidOperationException>(
            () => path.ReorderSteps([], Now));
        Assert.Equal("learning_path.invalid_status_transition", ex.Message);
    }

    [Fact]
    public void RemoveStep_DecreasesCountAndRenumbers()
    {
        var path = NewDraft();
        var s1 = path.AddStep("A", null, null, true, Now);
        var s2 = path.AddStep("B", null, null, true, Now);
        var s3 = path.AddStep("C", null, null, true, Now);

        path.RemoveStep(s2.Id, Now);

        Assert.Equal(2, path.Steps.Count);
        Assert.Equal(1, path.Steps[0].Order);
        Assert.Equal(2, path.Steps[1].Order);
        Assert.Contains(path.DomainEvents, e => e is LearningPathStepRemoved);
    }

    [Fact]
    public void RemoveStep_WithUnknownId_Throws()
    {
        var path = DraftWithStep();

        Assert.Throws<InvalidOperationException>(
            () => path.RemoveStep(StepId.New(), Now));
    }

    [Fact]
    public void Publish_FromDraft_WithStep_SetsPublishedAtAndRaisesEvent()
    {
        var path = DraftWithStep();

        path.Publish(Now);

        Assert.Equal(LearningPathStatus.Published, path.Status);
        Assert.Equal(Now, path.PublishedAt);
        Assert.Contains(path.DomainEvents, e => e is LearningPathPublished);
    }

    [Fact]
    public void Publish_WithNoSteps_Throws()
    {
        var path = NewDraft();

        var ex = Assert.Throws<InvalidOperationException>(() => path.Publish(Now));
        Assert.Equal("learning_path.requires_step", ex.Message);
    }

    [Fact]
    public void Publish_WhenAlreadyPublished_Throws()
    {
        var path = DraftWithStep();
        path.Publish(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => path.Publish(Now));
        Assert.Equal("learning_path.invalid_status_transition", ex.Message);
    }

    [Fact]
    public void Unpublish_FromPublished_ReturnsToDraft()
    {
        var path = DraftWithStep();
        path.Publish(Now);

        path.Unpublish(Now);

        Assert.Equal(LearningPathStatus.Draft, path.Status);
        Assert.Contains(path.DomainEvents, e => e is LearningPathUnpublished);
    }

    [Fact]
    public void Unpublish_FromDraft_Throws()
    {
        var path = NewDraft();

        var ex = Assert.Throws<InvalidOperationException>(() => path.Unpublish(Now));
        Assert.Equal("learning_path.invalid_status_transition", ex.Message);
    }

    [Fact]
    public void Archive_FromPublished_SetsArchived()
    {
        var path = DraftWithStep();
        path.Publish(Now);

        path.Archive(Now);

        Assert.Equal(LearningPathStatus.Archived, path.Status);
        Assert.Contains(path.DomainEvents, e => e is LearningPathArchived);
    }

    [Fact]
    public void Archive_FromDraft_SetsArchived()
    {
        var path = NewDraft();

        path.Archive(Now);

        Assert.Equal(LearningPathStatus.Archived, path.Status);
    }

    [Fact]
    public void Archive_WhenAlreadyArchived_Throws()
    {
        var path = NewDraft();
        path.Archive(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => path.Archive(Now));
        Assert.Equal("learning_path.invalid_status_transition", ex.Message);
    }

    [Fact]
    public void TenantId_IsolationPreserved()
    {
        var tenant1 = TenantId.New();
        var tenant2 = TenantId.New();
        var path1 = LearningPath.Create(PlanOwner.Studio(tenant1), "slug-a", "Title A", Now);
        var path2 = LearningPath.Create(PlanOwner.Studio(tenant2), "slug-a", "Title A", Now);

        Assert.NotEqual(path1.TenantId, path2.TenantId);
        Assert.Equal(tenant1, path1.TenantId);
        Assert.Equal(tenant2, path2.TenantId);
    }

    [Fact]
    public void Create_WithoutAnOwner_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => LearningPath.Create(default, "slug", "Title", Now));
        Assert.Equal("learning_path.owner_required", ex.Message);
    }

    [Fact]
    public void Create_StudioOwner_DerivesTheTenantFromTheOwner()
    {
        var path = NewDraft();

        Assert.Equal(PlanOwner.Studio(Tenant), path.Owner);
        Assert.Equal(Tenant, path.TenantId);
        var ev = Assert.Single(path.DomainEvents.OfType<LearningPathCreated>());
        Assert.Equal(PlanOwner.Studio(Tenant), ev.Owner);
        Assert.Equal(Tenant, ev.TenantId);
    }

    [Fact]
    public void Create_PractitionerOwner_HasNoTenant()
    {
        var owner = PlanOwner.Practitioner(PlatformActorId.From(Guid.NewGuid()));

        var path = LearningPath.Create(owner, "my-plan", "My plan", Now);

        Assert.Equal(owner, path.Owner);
        Assert.Null(path.TenantId);
        Assert.Null(Assert.Single(path.DomainEvents.OfType<LearningPathCreated>()).TenantId);
    }

    [Fact]
    public void AddStep_ClassTypeOnATeacherPlan_Throws()
    {
        var path = LearningPath.Create(PlanOwner.Practitioner(PlatformActorId.From(Guid.NewGuid())), "p", "P", Now);

        var ex = Assert.Throws<InvalidOperationException>(
            () => path.AddStep("Class", null, Guid.NewGuid(), isRequired: true, Now));
        Assert.Equal("learning_path.class_type_requires_studio_owner", ex.Message);
    }

    [Fact]
    public void AddStep_ContentOnlyStepOnATeacherPlan_IsAllowed()
    {
        var path = LearningPath.Create(PlanOwner.Practitioner(PlatformActorId.From(Guid.NewGuid())), "p", "P", Now);

        var step = path.AddStep("Lesson", Guid.NewGuid(), null, isRequired: true, Now);

        Assert.Single(path.Steps);
        Assert.Null(step.ClassTypeId);
    }

    [Fact]
    public void AddStep_ClassTypeOnAStudioPlan_IsAllowed()
    {
        var path = NewDraft();

        var step = path.AddStep("Class", null, Guid.NewGuid(), isRequired: true, Now);

        Assert.NotNull(step.ClassTypeId);
    }
}
