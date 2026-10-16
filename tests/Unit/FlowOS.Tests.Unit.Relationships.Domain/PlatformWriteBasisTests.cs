using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// ADR-0025 item 3 / D24-A0-1 — the platform half of «may these two people exchange messages».
public sealed class PlatformWriteBasisTests
{
    private readonly FakeEdgeRepository _edges = new();
    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly PlatformActorId _student = PlatformActorId.New();

    private PlatformWriteBasis Basis() => new(_edges);

    [Fact]
    public async Task OpenEdge_IsOpen()
    {
        await _edges.AddTeacherEdgeAsync(TeacherStudentEdge.Open(_teacher, _student), default);

        Assert.Equal(ChannelState.Open, await Basis().GetAsync(_teacher, _student, default));
    }

    // D24-Q12 — either side may write while a basis exists, so the answer cannot depend on the argument order.
    [Fact]
    public async Task OpenEdge_IsOpen_WhicheverSideAsks()
    {
        await _edges.AddTeacherEdgeAsync(TeacherStudentEdge.Open(_teacher, _student), default);

        Assert.Equal(ChannelState.Open, await Basis().GetAsync(_student, _teacher, default));
    }

    // INV-REL-007 — a closed channel is terminal, and it stays a record, not an absence.
    [Fact]
    public async Task RevokedChannel_IsRevoked_InBothOrders()
    {
        var edge = TeacherStudentEdge.Open(_teacher, _student);
        edge.RevokeChannel();
        await _edges.AddTeacherEdgeAsync(edge, default);

        Assert.Equal(ChannelState.Revoked, await Basis().GetAsync(_teacher, _student, default));
        Assert.Equal(ChannelState.Revoked, await Basis().GetAsync(_student, _teacher, default));
    }

    [Fact]
    public async Task NoEdge_IsNone()
    {
        Assert.Equal(ChannelState.None, await Basis().GetAsync(_teacher, _student, default));
    }

    // SeverTeacherEdgeHandler hard-deletes a severed edge: absence is the «severed» state.
    [Fact]
    public async Task SeveredEdge_IsNone()
    {
        var edge = TeacherStudentEdge.Open(_teacher, _student);
        await _edges.AddTeacherEdgeAsync(edge, default);
        await _edges.RemoveTeacherEdgeAsync(edge, default);

        Assert.Equal(ChannelState.None, await Basis().GetAsync(_teacher, _student, default));
    }

    // D24-I3 — student ↔ student and an instructor have no edge between them: no basis.
    [Fact]
    public async Task TwoStudentsOfTheSameTeacher_AreNone()
    {
        var other = PlatformActorId.New();
        await _edges.AddTeacherEdgeAsync(TeacherStudentEdge.Open(_teacher, _student), default);
        await _edges.AddTeacherEdgeAsync(TeacherStudentEdge.Open(_teacher, other), default);

        Assert.Equal(ChannelState.None, await Basis().GetAsync(_student, other, default));
    }

    [Fact]
    public async Task APersonWithThemselves_IsNone()
    {
        await _edges.AddTeacherEdgeAsync(TeacherStudentEdge.Open(_teacher, _student), default);

        Assert.Equal(ChannelState.None, await Basis().GetAsync(_teacher, _teacher, default));
    }

    // Edges in both directions: a closed channel is terminal, an open one the other way does not reopen it.
    [Fact]
    public async Task EdgesInBothDirections_OneClosed_IsRevoked()
    {
        var forward = TeacherStudentEdge.Open(_teacher, _student);
        forward.RevokeChannel();
        await _edges.AddTeacherEdgeAsync(forward, default);
        await _edges.AddTeacherEdgeAsync(TeacherStudentEdge.Open(_student, _teacher), default);

        Assert.Equal(ChannelState.Revoked, await Basis().GetAsync(_teacher, _student, default));
        Assert.Equal(ChannelState.Revoked, await Basis().GetAsync(_student, _teacher, default));
    }

    [Fact]
    public async Task EdgesInBothDirections_BothOpen_IsOpen()
    {
        await _edges.AddTeacherEdgeAsync(TeacherStudentEdge.Open(_teacher, _student), default);
        await _edges.AddTeacherEdgeAsync(TeacherStudentEdge.Open(_student, _teacher), default);

        Assert.Equal(ChannelState.Open, await Basis().GetAsync(_teacher, _student, default));
    }
}
