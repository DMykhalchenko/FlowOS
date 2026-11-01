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

    // DEC-283 (D28-M2, K10) — a per-edge override on top of StudentProfile.ShareContactPhone / ShareContactEmail (DEC-391):
    // null inherits the student's global switch (every edge that existed before this column does), true / false
    // is the student's choice for THIS teacher. An override can only narrow or restore what the global switch
    // allows: with the channel not shared there is nothing to show, whatever the override says.
    public bool? PhoneDisclosureOverride { get; private set; }
    public bool? EmailDisclosureOverride { get; private set; }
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

    // DEC-283 — the student's choice of whether THIS teacher sees one contact channel (null = inherit the
    // global setting). Refused on a closed channel: IsChannelOpen = false is terminal (INV-REL-007) and the
    // contact is hidden regardless, so a choice recorded there could never be observed. Idempotent, and raises
    // the event only when the stored value changes.
    public void SetContactDisclosureOverride(TeacherContactDisclosureKind channel, bool? show, DateTimeOffset now)
    {
        if (channel is not (TeacherContactDisclosureKind.Phone or TeacherContactDisclosureKind.Email))
            throw new InvalidOperationException("relationships.contact_disclosure_channel_invalid");

        if (!IsChannelOpen)
            throw new InvalidOperationException("relationships.channel_closed");

        var current = channel == TeacherContactDisclosureKind.Phone ? PhoneDisclosureOverride : EmailDisclosureOverride;
        if (current == show) return;

        if (channel == TeacherContactDisclosureKind.Phone)
            PhoneDisclosureOverride = show;
        else
            EmailDisclosureOverride = show;

        _domainEvents.Add(new EdgeContactDisclosureSet(Id, TeacherId, StudentId, channel, show, now));
    }

    // Whether this teacher may see the channel, given whether the student's global setting holds a value for it.
    // The gate comes first: a closed channel shows nothing, whatever either setting says.
    public bool CanSeeContact(TeacherContactDisclosureKind channel, bool globallyDisclosed)
    {
        if (!IsChannelOpen) return false;

        var overrideValue = channel switch
        {
            TeacherContactDisclosureKind.Phone => PhoneDisclosureOverride,
            TeacherContactDisclosureKind.Email => EmailDisclosureOverride,
            _ => throw new InvalidOperationException("relationships.contact_disclosure_channel_invalid"),
        };

        return globallyDisclosed && overrideValue != false;
    }

    // Private teacher-space marking — DEC-035: no public showcase, no trust weight.
    public void MarkTrusted() => IsTrusted = true;
    public void ClearTrusted() => IsTrusted = false;
}
