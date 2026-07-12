using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Relationships.Domain.Aggregates;

// Platform-scoped directed edge: student → studio (a Tenant). Backs the «Мої студії» follow (#2061b2).
// The studio is referenced by TenantId only; the edge is platform-owned (cross-tenant) and — critically —
// does NOT implement ITenantOwned (StudioId is a reference, not a tenancy-ownership marker), so it stays
// out of the tenant global filter and passes the platform-scope guards. Edge ≠ membership/booking:
// severing carries no history/ledger effect (mirror of StudentTeacherEdge).
public sealed class StudentStudioEdge : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public StudentStudioEdgeId Id { get; private set; }
    public PlatformActorId ActorId => StudentId;
    public PlatformActorId StudentId { get; private set; }
    public TenantId StudioId { get; private set; }
    public DateTimeOffset EstablishedAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();


    public void ClearDomainEvents() => _domainEvents.Clear();

    private StudentStudioEdge() { }

    private StudentStudioEdge(StudentStudioEdgeId id, PlatformActorId student, TenantId studio, DateTimeOffset establishedAt)
    {
        Id = id;
        StudentId = student;
        StudioId = studio;
        EstablishedAt = establishedAt;
    }

    // No self-edge guard: the student (actor) and studio (tenant) are distinct id types.
    public static StudentStudioEdge Open(PlatformActorId student, TenantId studio)
    {
        var edge = new StudentStudioEdge(StudentStudioEdgeId.New(), student, studio, DateTimeOffset.UtcNow);
        edge._domainEvents.Add(new StudentStudioEdgeEstablished(edge.Id, student, studio, edge.EstablishedAt));
        return edge;
    }

    // Student removes their own outgoing edge.
    public void Sever()
    {
        _domainEvents.Add(new StudentStudioEdgeSevered(Id, StudentId, StudioId, DateTimeOffset.UtcNow));
    }
}
