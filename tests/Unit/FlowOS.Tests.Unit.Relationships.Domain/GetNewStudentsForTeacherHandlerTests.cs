using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

public sealed class GetNewStudentsForTeacherHandlerTests
{
    [Fact]
    public async Task Handle_ReturnsTheTeachersStudentsAsRecentEdges()
    {
        var teacher = new PlatformActorId(Guid.NewGuid());
        var studentA = new PlatformActorId(Guid.NewGuid());
        var studentB = new PlatformActorId(Guid.NewGuid());

        var repo = new FakeEdgeRepository();
        await repo.AddTeacherEdgeAsync(TeacherStudentEdge.Open(teacher, studentA), CancellationToken.None);
        await repo.AddTeacherEdgeAsync(TeacherStudentEdge.Open(teacher, studentB), CancellationToken.None);

        var handler = new GetNewStudentsForTeacherHandler(repo);
        var result = await handler.HandleAsync(new GetNewStudentsForTeacherQuery(teacher), CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.Contains(result, e => e.StudentId == studentA);
        Assert.Contains(result, e => e.StudentId == studentB);
    }

    [Fact]
    public async Task Handle_ExcludesOtherTeachersEdges()
    {
        var teacher = new PlatformActorId(Guid.NewGuid());
        var otherTeacher = new PlatformActorId(Guid.NewGuid());
        var student = new PlatformActorId(Guid.NewGuid());

        var repo = new FakeEdgeRepository();
        await repo.AddTeacherEdgeAsync(TeacherStudentEdge.Open(otherTeacher, student), CancellationToken.None);

        var handler = new GetNewStudentsForTeacherHandler(repo);
        var result = await handler.HandleAsync(new GetNewStudentsForTeacherQuery(teacher), CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task Handle_RespectsTakeLimit_AndIsSortedNewestFirst()
    {
        var teacher = new PlatformActorId(Guid.NewGuid());
        var repo = new FakeEdgeRepository();
        for (var i = 0; i < 5; i++)
            await repo.AddTeacherEdgeAsync(TeacherStudentEdge.Open(teacher, new PlatformActorId(Guid.NewGuid())), CancellationToken.None);

        var handler = new GetNewStudentsForTeacherHandler(repo);
        var result = await handler.HandleAsync(new GetNewStudentsForTeacherQuery(teacher, Take: 3), CancellationToken.None);

        Assert.Equal(3, result.Count);
        for (var i = 1; i < result.Count; i++)
            Assert.True(result[i - 1].EstablishedAt >= result[i].EstablishedAt);
    }

    [Fact]
    public async Task Handle_CarriesWhetherTheStudentRevokedTheChannel()
    {
        var teacher = new PlatformActorId(Guid.NewGuid());
        var kept = new PlatformActorId(Guid.NewGuid());
        var revoked = new PlatformActorId(Guid.NewGuid());

        var repo = new FakeEdgeRepository();
        await repo.AddTeacherEdgeAsync(TeacherStudentEdge.Open(teacher, kept), CancellationToken.None);
        var revokedEdge = TeacherStudentEdge.Open(teacher, revoked);
        revokedEdge.RevokeChannel();
        await repo.AddTeacherEdgeAsync(revokedEdge, CancellationToken.None);

        var result = await new GetNewStudentsForTeacherHandler(repo)
            .HandleAsync(new GetNewStudentsForTeacherQuery(teacher), CancellationToken.None);

        Assert.True(result.Single(e => e.StudentId == kept).IsChannelOpen);
        Assert.False(result.Single(e => e.StudentId == revoked).IsChannelOpen);
    }
}
