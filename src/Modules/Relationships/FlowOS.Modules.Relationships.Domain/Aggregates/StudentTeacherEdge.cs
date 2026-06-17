using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Aggregates;

// Platform-scoped directed edge: student → teacher (DEC-033, RES-009).
// The student is the source actor and owns this edge.
// Edge ≠ ledger: severing never modifies trust history.
public sealed class StudentTeacherEdge : IPlatformOwned
{
    private readonly List<object> _domainEvents = [];

    public StudentTeacherEdgeId Id { get; private set; }
    public PlatformActorId ActorId => StudentId;
    public PlatformActorId StudentId { get; private set; }
    public PlatformActorId TeacherId { get; private set; }
    public DateTimeOffset EstablishedAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    private StudentTeacherEdge() { }

    private StudentTeacherEdge(StudentTeacherEdgeId id, PlatformActorId student, PlatformActorId teacher, DateTimeOffset establishedAt)
    {
        Id = id;
        StudentId = student;
        TeacherId = teacher;
        EstablishedAt = establishedAt;
    }

    // EDGE-001 analogue: an actor cannot edge themselves.
    public static StudentTeacherEdge Open(PlatformActorId student, PlatformActorId teacher)
    {
        if (student == teacher)
            throw new InvalidOperationException("relationships.self_edge_forbidden");

        var edge = new StudentTeacherEdge(StudentTeacherEdgeId.New(), student, teacher, DateTimeOffset.UtcNow);
        edge._domainEvents.Add(new StudentEdgeEstablished(edge.Id, student, teacher, edge.EstablishedAt));
        return edge;
    }

    // Student removes their own outgoing edge.
    public void Sever()
    {
        _domainEvents.Add(new StudentEdgeSevered(Id, StudentId, TeacherId, DateTimeOffset.UtcNow));
    }
}
