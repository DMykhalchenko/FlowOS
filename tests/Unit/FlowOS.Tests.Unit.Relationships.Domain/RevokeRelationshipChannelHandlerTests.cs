using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// #4910: the handler used to delete the edge row on revoke, contradicting both the
// aggregate's own RevokeChannel() comment and the ratified retention policy
// (docs/architecture/data-retention.md — deleting it destroys the other party's
// own relationship record too).
public sealed class RevokeRelationshipChannelHandlerTests
{
    [Fact]
    public async Task HandleAsync_RetainsTheEdgeRow()
    {
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        var edges = new FakeEdgeRepository();
        await edges.AddTeacherEdgeAsync(TeacherStudentEdge.Open(teacher, student), CancellationToken.None);
        var handler = new RevokeRelationshipChannelHandler(edges);

        await handler.HandleAsync(new RevokeRelationshipChannelCommand(student, teacher), CancellationToken.None);

        var retained = Assert.Single(edges.TeacherEdges);
        Assert.Equal(teacher, retained.TeacherId);
        Assert.Equal(student, retained.StudentId);
    }

    // #5329/DEC-123 point 3 — the persisted state is what GetTeachersWithOpenChannelForStudentAsync
    // (and the settings surface that reads it) actually depends on.
    [Fact]
    public async Task HandleAsync_ClosesTheChannel()
    {
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        var edges = new FakeEdgeRepository();
        await edges.AddTeacherEdgeAsync(TeacherStudentEdge.Open(teacher, student), CancellationToken.None);
        var handler = new RevokeRelationshipChannelHandler(edges);

        await handler.HandleAsync(new RevokeRelationshipChannelCommand(student, teacher), CancellationToken.None);

        var retained = Assert.Single(edges.TeacherEdges);
        Assert.False(retained.IsChannelOpen);
        Assert.Empty(await edges.GetTeachersWithOpenChannelForStudentAsync(student, CancellationToken.None));
    }

    [Fact]
    public async Task HandleAsync_CalledTwice_IsIdempotent()
    {
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        var edges = new FakeEdgeRepository();
        await edges.AddTeacherEdgeAsync(TeacherStudentEdge.Open(teacher, student), CancellationToken.None);
        var handler = new RevokeRelationshipChannelHandler(edges);

        await handler.HandleAsync(new RevokeRelationshipChannelCommand(student, teacher), CancellationToken.None);
        await handler.HandleAsync(new RevokeRelationshipChannelCommand(student, teacher), CancellationToken.None);

        var retained = Assert.Single(edges.TeacherEdges);
        Assert.False(retained.IsChannelOpen);
    }

    [Fact]
    public async Task HandleAsync_MissingEdge_Throws()
    {
        var edges = new FakeEdgeRepository();
        var handler = new RevokeRelationshipChannelHandler(edges);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new RevokeRelationshipChannelCommand(PlatformActorId.New(), PlatformActorId.New()), CancellationToken.None));

        Assert.Equal("relationships.edge_not_found", ex.Message);
    }
}
