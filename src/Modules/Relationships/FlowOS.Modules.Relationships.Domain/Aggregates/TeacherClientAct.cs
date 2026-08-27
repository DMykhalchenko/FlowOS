// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Relationships.Domain.Aggregates;

// DEC-097 — one immutable row per (teacher, client, occurrence). A client relationship is DERIVED by
// reading the chain (GetClientRelationshipsForTeacherQuery), never stored as a mutable edge: mirrors
// ADR-0012 decision 4 ("Occurrence != trust-movement") at the teacher<->client scale. Append-only —
// there is no Sever/Unlink here; history is never rewritten (ADR-0012's own cross-context rule).
//
// IPlatformOwned, no TenantId: the row carries only opaque PlatformActorIds and an opaque occurrence
// reference (INV-REL-003, isolation-by-construction). It carries zero PII (INV-REL-004) — any display
// name lives on the separate TeacherClientProfile, never here.
public sealed class TeacherClientAct : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public TeacherClientActId Id { get; private set; }
    public PlatformActorId ActorId => TeacherId;
    public PlatformActorId TeacherId { get; private set; }
    public PlatformActorId ClientActorId { get; private set; }
    public TeacherClientActRole EdgeKind { get; private set; }
    public Guid OccurrenceRef { get; private set; }
    public DateTimeOffset OccurredAtUtc { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private TeacherClientAct() { }

    private TeacherClientAct(
        TeacherClientActId id,
        PlatformActorId teacherId,
        PlatformActorId clientActorId,
        TeacherClientActRole edgeKind,
        Guid occurrenceRef,
        DateTimeOffset occurredAtUtc)
    {
        Id = id;
        TeacherId = teacherId;
        ClientActorId = clientActorId;
        EdgeKind = edgeKind;
        OccurrenceRef = occurrenceRef;
        OccurredAtUtc = occurredAtUtc;
    }

    // INV-REL-006 (owner ruling, DEC-097 Q2): a domain-layer guard against a student<->student row,
    // in addition to the composing handler's own partition. The client side of a TeacherClientAct is
    // always implicit-Student, so the only thing to guard is that the acting side is never a Student
    // itself — TeacherClientActRole has no Student member at all, which makes the invalid state
    // unrepresentable rather than merely checked. teacherId == clientActorId is refused for the same
    // reason TeacherStudentEdge.Open refuses a self-edge.
    public static TeacherClientAct Record(
        PlatformActorId teacherId,
        PlatformActorId clientActorId,
        TeacherClientActRole edgeKind,
        Guid occurrenceRef,
        DateTimeOffset occurredAtUtc)
    {
        if (teacherId == clientActorId)
            throw new InvalidOperationException("relationships.self_act_forbidden");

        var act = new TeacherClientAct(
            TeacherClientActId.New(), teacherId, clientActorId, edgeKind, occurrenceRef, occurredAtUtc);

        act._domainEvents.Add(new TeacherClientActRecorded(
            act.Id, teacherId, clientActorId, edgeKind, occurrenceRef, occurredAtUtc));

        return act;
    }
}
