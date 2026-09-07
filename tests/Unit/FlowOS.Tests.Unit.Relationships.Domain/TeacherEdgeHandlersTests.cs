using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// #4953 — EstablishTeacherEdgeHandler/SeverTeacherEdgeHandler/GetStudentsForTeacherHandler had no test
// coverage before this issue gave them a real caller (TeacherStudentEdgeClient, DEC-123 point 2's named
// exception). Covers exactly the test plan the issue names: idempotency of Open (via the handler, since
// TeacherStudentEdge.Open() itself has no idempotency concept — that lives at the Application layer),
// and Sever's missing-edge refusal.
public sealed class EstablishTeacherEdgeHandlerTests
{
    [Fact]
    public async Task HandleAsync_NoExistingEdge_CreatesOne()
    {
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        var edges = new FakeEdgeRepository();
        var handler = new EstablishTeacherEdgeHandler(edges);

        await handler.HandleAsync(new EstablishTeacherEdgeCommand(teacher, student), CancellationToken.None);

        var edge = Assert.Single(edges.TeacherEdges);
        Assert.Equal(teacher, edge.TeacherId);
        Assert.Equal(student, edge.StudentId);
        Assert.Equal(1, edges.SaveChangesCallCount);
    }

    [Fact]
    public async Task HandleAsync_EdgeAlreadyExists_IsIdempotent_NoDuplicateNoSave()
    {
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        var edges = new FakeEdgeRepository();
        await edges.AddTeacherEdgeAsync(TeacherStudentEdge.Open(teacher, student), CancellationToken.None);
        var handler = new EstablishTeacherEdgeHandler(edges);

        await handler.HandleAsync(new EstablishTeacherEdgeCommand(teacher, student), CancellationToken.None);

        Assert.Single(edges.TeacherEdges);
        Assert.Equal(0, edges.SaveChangesCallCount);
    }
}

public sealed class SeverTeacherEdgeHandlerTests
{
    [Fact]
    public async Task HandleAsync_ExistingEdge_RemovesIt()
    {
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        var edges = new FakeEdgeRepository();
        await edges.AddTeacherEdgeAsync(TeacherStudentEdge.Open(teacher, student), CancellationToken.None);
        var handler = new SeverTeacherEdgeHandler(edges);

        await handler.HandleAsync(new SeverTeacherEdgeCommand(teacher, student), CancellationToken.None);

        Assert.Empty(edges.TeacherEdges);
    }

    [Fact]
    public async Task HandleAsync_MissingEdge_Throws()
    {
        var edges = new FakeEdgeRepository();
        var handler = new SeverTeacherEdgeHandler(edges);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new SeverTeacherEdgeCommand(PlatformActorId.New(), PlatformActorId.New()), CancellationToken.None));

        Assert.Equal("relationships.edge_not_found", ex.Message);
    }
}

public sealed class GetStudentsForTeacherHandlerTests
{
    [Fact]
    public async Task HandleAsync_ReturnsOnlyThisTeachersStudents()
    {
        var teacher = PlatformActorId.New();
        var otherTeacher = PlatformActorId.New();
        var studentA = PlatformActorId.New();
        var studentB = PlatformActorId.New();
        var edges = new FakeEdgeRepository();
        await edges.AddTeacherEdgeAsync(TeacherStudentEdge.Open(teacher, studentA), CancellationToken.None);
        await edges.AddTeacherEdgeAsync(TeacherStudentEdge.Open(teacher, studentB), CancellationToken.None);
        await edges.AddTeacherEdgeAsync(TeacherStudentEdge.Open(otherTeacher, PlatformActorId.New()), CancellationToken.None);
        var handler = new GetStudentsForTeacherHandler(edges);

        var result = await handler.HandleAsync(new GetStudentsForTeacherQuery(teacher), CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.Contains(studentA, result);
        Assert.Contains(studentB, result);
    }

    [Fact]
    public async Task HandleAsync_NoEdges_ReturnsEmpty()
    {
        var edges = new FakeEdgeRepository();
        var handler = new GetStudentsForTeacherHandler(edges);

        var result = await handler.HandleAsync(new GetStudentsForTeacherQuery(PlatformActorId.New()), CancellationToken.None);

        Assert.Empty(result);
    }
}
