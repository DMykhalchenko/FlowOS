// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Relationships.Domain.Aggregates;

// Platform-scoped directed edge: teacher → student (DEC-033, RES-009).
// Source actor owns this edge and may sever it. The student may also revoke the
// channel-right (RelationshipChannelRevoked) — privacy keystone per RES-009.
// IsTrusted is private teacher-space metadata only; never exposed to the student
// or tenant scope (DEC-035).
public sealed class TeacherStudentEdge : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public TeacherStudentEdgeId Id { get; private set; }
    public PlatformActorId ActorId => TeacherId;
    public PlatformActorId TeacherId { get; private set; }
    public PlatformActorId StudentId { get; private set; }
    public bool IsTrusted { get; private set; }
    public bool IsChannelOpen { get; private set; }
    public DateTimeOffset EstablishedAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();


    public void ClearDomainEvents() => _domainEvents.Clear();

    private TeacherStudentEdge() { }

    private TeacherStudentEdge(TeacherStudentEdgeId id, PlatformActorId teacher, PlatformActorId student, DateTimeOffset establishedAt)
    {
        Id = id;
        TeacherId = teacher;
        StudentId = student;
        EstablishedAt = establishedAt;
        IsChannelOpen = true;
    }

    // EDGE-001 analogue: an actor cannot edge themselves.
    public static TeacherStudentEdge Open(PlatformActorId teacher, PlatformActorId student)
    {
        if (teacher == student)
            throw new InvalidOperationException("relationships.self_edge_forbidden");

        var edge = new TeacherStudentEdge(TeacherStudentEdgeId.New(), teacher, student, DateTimeOffset.UtcNow);
        edge._domainEvents.Add(new TeacherEdgeEstablished(edge.Id, teacher, student, edge.EstablishedAt));
        return edge;
    }

    // Teacher removes their own outgoing edge.
    public void Sever()
    {
        _domainEvents.Add(new TeacherEdgeSevered(Id, TeacherId, StudentId, DateTimeOffset.UtcNow));
    }

    // Student revokes the teacher's channel-right (does not delete the edge record;
    // the consumer must stop delivery on RelationshipChannelRevoked). #5329/DEC-123 point 3 —
    // IsChannelOpen is the persisted answer to "does this teacher still have channel-right for
    // this student?"; a second call is a no-op rather than re-raising the event, so a retried
    // command (or a student clicking twice) never produces a duplicate outbox row.
    public void RevokeChannel()
    {
        if (!IsChannelOpen) return;

        IsChannelOpen = false;
        _domainEvents.Add(new RelationshipChannelRevoked(Id, TeacherId, StudentId, DateTimeOffset.UtcNow));
    }

    // Private teacher-space marking — DEC-035: no public showcase, no trust weight.
    public void MarkTrusted() => IsTrusted = true;
    public void ClearTrusted() => IsTrusted = false;
}
