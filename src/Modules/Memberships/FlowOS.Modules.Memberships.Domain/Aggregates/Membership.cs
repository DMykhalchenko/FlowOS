using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Aggregates;

public sealed class Membership : ITenantOwned
{
    private readonly List<object> _events = [];
    private readonly HashSet<Guid> _consumedAttendances = [];

    public MembershipId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public MembershipClientId ClientId { get; private set; }
    public string PlanName { get; private set; } = string.Empty;
    public int RemainingVisits { get; private set; }
    public MembershipStatus Status { get; private set; }
    public DateTimeOffset ValidFrom { get; private set; }
    public DateTimeOffset ValidUntil { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    // Required by EF Core for materialization.
    private Membership() { }

    private Membership(
        MembershipId id,
        TenantId tenantId,
        MembershipClientId clientId,
        string planName,
        int visits,
        DateTimeOffset validFrom,
        DateTimeOffset validUntil)
    {
        Id = id;
        TenantId = tenantId;
        ClientId = clientId;
        PlanName = planName;
        RemainingVisits = visits;
        Status = MembershipStatus.Active;
        ValidFrom = validFrom;
        ValidUntil = validUntil;
    }

    public static Membership Create(
        TenantId tenantId,
        MembershipClientId clientId,
        string planName,
        int visits,
        DateTimeOffset validFrom,
        DateTimeOffset validUntil)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(planName);

        if (visits <= 0)
            throw new InvalidOperationException("membership.visits_invalid");

        if (validUntil <= validFrom)
            throw new InvalidOperationException("membership.invalid_validity_period");

        var membership = new Membership(MembershipId.New(), tenantId, clientId, planName, visits, validFrom, validUntil);
        membership._events.Add(new MembershipActivated(
            tenantId, membership.Id, clientId, planName, visits, validFrom, validUntil, DateTimeOffset.UtcNow));
        return membership;
    }

    public void Suspend(string reasonCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);

        if (Status == MembershipStatus.Suspended)
            return;

        if (Status == MembershipStatus.Expired)
            throw new InvalidOperationException("membership.already_expired");

        Status = MembershipStatus.Suspended;
        _events.Add(new MembershipSuspended(TenantId, Id, reasonCode, DateTimeOffset.UtcNow));
    }

    public void MarkExpired(DateTimeOffset now)
    {
        if (Status == MembershipStatus.Expired)
            return;

        Status = MembershipStatus.Expired;
        _events.Add(new MembershipExpired(TenantId, Id, now));
    }

    /// <summary>
    /// Consumes one visit for a given attendance. Idempotent — the same attendanceId is never consumed twice.
    /// Returns false when the attendance was already consumed (idempotent duplicate); throws on invariant violations.
    /// </summary>
    public bool TryConsumeVisit(Guid attendanceId, Guid bookingId, DateTimeOffset now)
    {
        if (_consumedAttendances.Contains(attendanceId))
            return false;

        if (Status == MembershipStatus.Expired || now > ValidUntil)
            throw new InvalidOperationException("membership.expired");

        if (Status == MembershipStatus.Suspended)
            throw new InvalidOperationException("membership.inactive");

        if (RemainingVisits <= 0)
            throw new InvalidOperationException("membership.visits_exhausted");

        RemainingVisits -= 1;
        _consumedAttendances.Add(attendanceId);
        _events.Add(new VisitConsumed(TenantId, Id, attendanceId, bookingId, RemainingVisits, now));
        return true;
    }

    public bool IsValidAt(DateTimeOffset now) =>
        Status == MembershipStatus.Active && now >= ValidFrom && now <= ValidUntil && RemainingVisits > 0;
}
