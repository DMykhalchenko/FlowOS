using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

public sealed class TeacherClientActTests
{
    private static PlatformActorId AnActor() => PlatformActorId.New();

    [Fact]
    public void Record_CreatesActAndEmitsEvent()
    {
        var teacher = AnActor();
        var client = AnActor();
        var occurrenceRef = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var act = TeacherClientAct.Record(teacher, client, TeacherClientActRole.Teacher, occurrenceRef, now);

        Assert.Equal(teacher, act.TeacherId);
        Assert.Equal(client, act.ClientActorId);
        Assert.Equal(teacher, act.ActorId);
        Assert.Equal(TeacherClientActRole.Teacher, act.EdgeKind);
        Assert.Equal(occurrenceRef, act.OccurrenceRef);
        Assert.Equal(now, act.OccurredAtUtc);

        var evt = Assert.Single(act.DomainEvents.OfType<TeacherClientActRecorded>());
        Assert.Equal(teacher, evt.TeacherId);
        Assert.Equal(client, evt.ClientActorId);
        Assert.Equal(occurrenceRef, evt.OccurrenceRef);
    }

    [Fact]
    public void Record_HostEdgeKind_IsCarried()
    {
        var act = TeacherClientAct.Record(AnActor(), AnActor(), TeacherClientActRole.Host, Guid.NewGuid(), DateTimeOffset.UtcNow);

        Assert.Equal(TeacherClientActRole.Host, act.EdgeKind);
    }

    [Fact]
    public void Record_SelfAct_Throws()
    {
        var actor = AnActor();

        var ex = Assert.Throws<InvalidOperationException>(
            () => TeacherClientAct.Record(actor, actor, TeacherClientActRole.Teacher, Guid.NewGuid(), DateTimeOffset.UtcNow));

        Assert.Equal("relationships.self_act_forbidden", ex.Message);
    }

    // INV-REL-006 (DEC-097) — a student<->student row is structurally unrepresentable: the acting side
    // is typed TeacherClientActRole, which has no Student member at all, so there is no argument value
    // that could construct one. This test documents the invariant rather than exercising a branch.
    [Fact]
    public void EdgeKind_HasNoStudentMember()
    {
        Assert.DoesNotContain("Student", Enum.GetNames<TeacherClientActRole>());
    }
}
