using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// #2061b2 — the student→studio follow edge (studio = TenantId). Unlike the student→teacher follow
// (converged onto FollowEdge and retired in #2191), the studio leg keeps its own edge because a
// TenantId followee cannot sit on the platform-actor-scoped FollowEdge.
public sealed class StudentStudioEdgeTests
{
    private static readonly PlatformActorId Student = new(Guid.NewGuid());
    private static readonly TenantId Studio = new(Guid.NewGuid());

    [Fact]
    public void Open_SetsFields_AndRaisesEstablished()
    {
        var edge = StudentStudioEdge.Open(Student, Studio);

        Assert.Equal(Student, edge.StudentId);
        Assert.Equal(Studio, edge.StudioId);
        Assert.Equal(Student, edge.ActorId);   // the student owns the edge
        Assert.Single(edge.DomainEvents.OfType<StudentStudioEdgeEstablished>());
    }

    [Fact]
    public void Sever_RaisesSevered()
    {
        var edge = StudentStudioEdge.Open(Student, Studio);
        edge.Sever();
        Assert.Single(edge.DomainEvents.OfType<StudentStudioEdgeSevered>());
    }

    [Fact]
    public async Task Establish_IsIdempotent()
    {
        var repo = new FakeEdgeRepository();
        var handler = new EstablishStudentStudioEdgeHandler(repo);

        await handler.HandleAsync(new EstablishStudentStudioEdgeCommand(Student, Studio), CancellationToken.None);
        await handler.HandleAsync(new EstablishStudentStudioEdgeCommand(Student, Studio), CancellationToken.None);

        Assert.Single(await repo.GetStudiosForStudentAsync(Student, CancellationToken.None));
    }

    [Fact]
    public async Task Sever_Missing_ThrowsEdgeNotFound()
    {
        var handler = new SeverStudentStudioEdgeHandler(new FakeEdgeRepository());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new SeverStudentStudioEdgeCommand(Student, Studio), CancellationToken.None));
        Assert.Equal("relationships.edge_not_found", ex.Message);
    }
}
