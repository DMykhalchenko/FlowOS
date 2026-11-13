// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.LearningPaths.Application;

// #10290 — the «enrolled in one of the teacher's plans» half of IPractitionerStudentFact.
public sealed class PractitionerPlanStudentFactTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 13, 12, 0, 0, TimeSpan.Zero);

    private static LearningPath PublishedPath(PlanOwner owner)
    {
        var path = LearningPath.Create(owner, "plan", "Plan", Now);
        path.AddStep("Lesson", Guid.NewGuid(), null, isRequired: true, Now);
        path.Publish(Now);
        return path;
    }

    [Fact]
    public async Task Holds_ForAnActorEnrolledInTheTeachersPlan_AndForNobodyElse()
    {
        var teacher = PlatformActorId.New();
        var otherTeacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        var path = PublishedPath(PlanOwner.Practitioner(teacher));
        var enrollments = new FakeEnrollmentRepository();
        await new EnrolStudentHandler(new FakeLearningPathRepository(path), enrollments)
            .HandleAsync(new EnrolStudentCommand(PlanOwner.Practitioner(teacher), path.Id, EnrollmentSubject.OfActor(student)), CancellationToken.None);
        var fact = new PractitionerPlanStudentFact(enrollments);

        Assert.True(await fact.HoldsAsync(teacher, student, CancellationToken.None));
        Assert.False(await fact.HoldsAsync(teacher, PlatformActorId.New(), CancellationToken.None));
        Assert.False(await fact.HoldsAsync(otherTeacher, student, CancellationToken.None));
    }

    [Fact]
    public async Task DoesNotHold_ForAStudiosClientWhoseGuidEqualsTheActors()
    {
        // ADR-0019: a studio plan whose owner Guid equals the teacher's, and a client whose Guid equals the student's, is not the teacher's plan.
        var shared = Guid.NewGuid();
        var studentGuid = Guid.NewGuid();
        var studioOwner = PlanOwner.Studio(new TenantId(shared));
        var path = PublishedPath(studioOwner);
        var enrollments = new FakeEnrollmentRepository();
        await new EnrolStudentHandler(new FakeLearningPathRepository(path), enrollments)
            .HandleAsync(new EnrolStudentCommand(studioOwner, path.Id, EnrollmentSubject.OfClient(studentGuid)), CancellationToken.None);

        Assert.False(await new PractitionerPlanStudentFact(enrollments)
            .HoldsAsync(PlatformActorId.From(shared), PlatformActorId.From(studentGuid), CancellationToken.None));
    }
}
