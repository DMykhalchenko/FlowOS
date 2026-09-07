using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

public sealed class TeacherStudentEdgeTests
{
    private static PlatformActorId AnActor() => PlatformActorId.New();

    [Fact]
    public void Open_EstablishesEdgeAndEmitsEvent()
    {
        var teacher = AnActor();
        var student = AnActor();

        var edge = TeacherStudentEdge.Open(teacher, student);

        Assert.Equal(teacher, edge.TeacherId);
        Assert.Equal(student, edge.StudentId);
        Assert.False(edge.IsTrusted);
        Assert.True(edge.IsChannelOpen);
        var evt = Assert.Single(edge.DomainEvents.OfType<TeacherEdgeEstablished>());
        Assert.Equal(teacher, evt.TeacherId);
        Assert.Equal(student, evt.StudentId);
    }

    [Fact]
    public void Open_SelfEdge_Throws()
    {
        var actor = AnActor();
        var ex = Assert.Throws<InvalidOperationException>(() => TeacherStudentEdge.Open(actor, actor));
        Assert.Equal("relationships.self_edge_forbidden", ex.Message);
    }

    [Fact]
    public void Sever_EmitsTeacherEdgeSevered()
    {
        var edge = TeacherStudentEdge.Open(AnActor(), AnActor());

        edge.Sever();

        Assert.Single(edge.DomainEvents.OfType<TeacherEdgeSevered>());
    }

    [Fact]
    public void RevokeChannel_EmitsRelationshipChannelRevokedAndPersistsClosedState()
    {
        var edge = TeacherStudentEdge.Open(AnActor(), AnActor());

        edge.RevokeChannel();

        Assert.False(edge.IsChannelOpen);
        Assert.Single(edge.DomainEvents.OfType<RelationshipChannelRevoked>());
    }

    // #5329/DEC-123 point 3 — a second call (a retried command, or a student clicking twice) must not
    // re-raise the event: the aggregate is already in the target state, so nothing changed.
    [Fact]
    public void RevokeChannel_CalledTwice_IsIdempotentAndRaisesEventOnce()
    {
        var edge = TeacherStudentEdge.Open(AnActor(), AnActor());

        edge.RevokeChannel();
        edge.RevokeChannel();

        Assert.False(edge.IsChannelOpen);
        Assert.Single(edge.DomainEvents.OfType<RelationshipChannelRevoked>());
    }

    [Fact]
    public void MarkTrusted_SetsFlagWithoutEvent()
    {
        var edge = TeacherStudentEdge.Open(AnActor(), AnActor());

        edge.MarkTrusted();

        Assert.True(edge.IsTrusted);
        Assert.Empty(edge.DomainEvents.OfType<TeacherEdgeEstablished>().Skip(1));
    }

    [Fact]
    public void ClearTrusted_ClearsFlag()
    {
        var edge = TeacherStudentEdge.Open(AnActor(), AnActor());
        edge.MarkTrusted();

        edge.ClearTrusted();

        Assert.False(edge.IsTrusted);
    }

    [Fact]
    public void ActorId_EqualsTeacherId()
    {
        var teacher = AnActor();
        var edge = TeacherStudentEdge.Open(teacher, AnActor());

        Assert.Equal(teacher, edge.ActorId);
    }
}
