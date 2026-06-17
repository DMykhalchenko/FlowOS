using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

public sealed class StudentTeacherEdgeTests
{
    private static PlatformActorId AnActor() => PlatformActorId.New();

    [Fact]
    public void Open_EstablishesEdgeAndEmitsEvent()
    {
        var student = AnActor();
        var teacher = AnActor();

        var edge = StudentTeacherEdge.Open(student, teacher);

        Assert.Equal(student, edge.StudentId);
        Assert.Equal(teacher, edge.TeacherId);
        var evt = Assert.Single(edge.DomainEvents.OfType<StudentEdgeEstablished>());
        Assert.Equal(student, evt.StudentId);
        Assert.Equal(teacher, evt.TeacherId);
    }

    [Fact]
    public void Open_SelfEdge_Throws()
    {
        var actor = AnActor();
        var ex = Assert.Throws<InvalidOperationException>(() => StudentTeacherEdge.Open(actor, actor));
        Assert.Equal("relationships.self_edge_forbidden", ex.Message);
    }

    [Fact]
    public void Sever_EmitsStudentEdgeSevered()
    {
        var edge = StudentTeacherEdge.Open(AnActor(), AnActor());

        edge.Sever();

        Assert.Single(edge.DomainEvents.OfType<StudentEdgeSevered>());
    }

    [Fact]
    public void ActorId_EqualsStudentId()
    {
        var student = AnActor();
        var edge = StudentTeacherEdge.Open(student, AnActor());

        Assert.Equal(student, edge.ActorId);
    }

    // Anti-gaming EDGE-001: student↔student signals are forbidden at the Attendance layer.
    // At the Relationships layer: no StudentStudentEdge aggregate exists by design —
    // the only directed edge types are teacher→student and student→teacher.
    [Fact]
    public void StudentToStudentEdge_IsStructurallyImpossible_NoAggregateExists()
    {
        // This test documents the structural enforcement: there is no type or factory
        // for a student↔student edge. Verification: the domain assembly exposes only
        // TeacherStudentEdge and StudentTeacherEdge in the Aggregates namespace.
        var edgeTypes = typeof(StudentTeacherEdge).Assembly
            .GetTypes()
            .Where(t => t.Namespace == "FlowOS.Modules.Relationships.Domain.Aggregates")
            .Select(t => t.Name)
            .ToHashSet();

        Assert.Contains("TeacherStudentEdge", edgeTypes);
        Assert.Contains("StudentTeacherEdge", edgeTypes);
        Assert.DoesNotContain("StudentStudentEdge", edgeTypes);
    }
}
