using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Ports;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Web.LearningPaths;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #6306, DEC-146 rule 4 — EnrollmentClient.EnrolIntoTeacherPlanAsync composes the TeacherStudentEdge
// check itself (LearningPaths.Application must never reference Relationships, this feature's own AC).
public sealed class EnrollmentClientTeacherEnrolTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly PlatformActorId Teacher = PlatformActorId.From(Guid.NewGuid());
    private static readonly PlatformActorId Student = PlatformActorId.From(Guid.NewGuid());

    [Fact]
    public async Task NoOpenEdge_RefusesBeforeTouchingLearningPathsAtAll()
    {
        var edges = Substitute.For<ITeacherStudentEdgeClient>();
        edges.HasOpenChannelAsync(Teacher, Student, Arg.Any<CancellationToken>()).Returns(false);

        var services = new ServiceCollection();
        services.AddSingleton(edges);
        using var provider = services.BuildServiceProvider();
        var sut = new EnrollmentClient(provider.GetRequiredService<IServiceScopeFactory>());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sut.EnrolIntoTeacherPlanAsync(Teacher, Guid.NewGuid(), Student, CancellationToken.None));

        Assert.Equal(DomainErrorCodes.Enrollment.NoOpenTeacherEdge, ex.Message);
    }

    [Fact]
    public async Task OpenEdge_EnrolsTheStudentIntoTheTeachersOwnPlan()
    {
        var owner = PlanOwner.Practitioner(Teacher);
        var path = LearningPath.Create(owner, "mine", "Mine", Now);
        path.AddStep("Lesson", null, null, isRequired: true, Now);
        path.Publish(Now);

        var edges = Substitute.For<ITeacherStudentEdgeClient>();
        edges.HasOpenChannelAsync(Teacher, Student, Arg.Any<CancellationToken>()).Returns(true);

        var paths = Substitute.For<ILearningPathRepository>();
        paths.FindAsync(path.Id, owner, Arg.Any<CancellationToken>()).Returns(path);

        var enrollments = Substitute.For<IEnrollmentRepository>();

        var services = new ServiceCollection();
        services.AddSingleton(edges);
        services.AddSingleton(paths);
        services.AddSingleton(enrollments);
        services.AddSingleton(Substitute.For<IPointsPort>());
        services.AddScoped<EnrolStudentHandler>();
        using var provider = services.BuildServiceProvider();
        var sut = new EnrollmentClient(provider.GetRequiredService<IServiceScopeFactory>());

        var result = await sut.EnrolIntoTeacherPlanAsync(Teacher, path.Id.Value, Student, CancellationToken.None);

        Assert.Equal(path.Id.Value, result.LearningPathId);
        await enrollments.Received(1).AddAsync(Arg.Is<Enrollment>(e => e.Subject == EnrollmentSubject.OfActor(Student)), Arg.Any<CancellationToken>());
    }
}
