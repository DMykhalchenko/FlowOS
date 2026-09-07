using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

public sealed class GetTeachersWithOpenChannelForStudentHandlerTests
{
    [Fact]
    public async Task HandleAsync_ReturnsOnlyTeachersWithOpenChannel()
    {
        var student = PlatformActorId.New();
        var openTeacher = PlatformActorId.New();
        var revokedTeacher = PlatformActorId.New();
        var edges = new FakeEdgeRepository();

        var openEdge = TeacherStudentEdge.Open(openTeacher, student);
        var revokedEdge = TeacherStudentEdge.Open(revokedTeacher, student);
        revokedEdge.RevokeChannel();
        await edges.AddTeacherEdgeAsync(openEdge, CancellationToken.None);
        await edges.AddTeacherEdgeAsync(revokedEdge, CancellationToken.None);

        var handler = new GetTeachersWithOpenChannelForStudentHandler(edges);
        var result = await handler.HandleAsync(new GetTeachersWithOpenChannelForStudentQuery(student), CancellationToken.None);

        var teacher = Assert.Single(result);
        Assert.Equal(openTeacher, teacher);
    }

    [Fact]
    public async Task HandleAsync_NoEdges_ReturnsEmpty()
    {
        var edges = new FakeEdgeRepository();
        var handler = new GetTeachersWithOpenChannelForStudentHandler(edges);

        var result = await handler.HandleAsync(new GetTeachersWithOpenChannelForStudentQuery(PlatformActorId.New()), CancellationToken.None);

        Assert.Empty(result);
    }
}
