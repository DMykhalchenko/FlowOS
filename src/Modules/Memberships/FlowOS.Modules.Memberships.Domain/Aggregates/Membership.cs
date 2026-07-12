using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Memberships.Domain.Aggregates;

public sealed class Membership : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];
    private readonly HashSet<Guid> _consumedAttendances = [];

    public MembershipId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public MembershipClientId ClientId { get; private set; }
    public string PlanName { get; private set; } = string.Empty;
    public int RemainingVisits { get; private set; }

    /// <summary>
    /// When true the membership is bounded only by <see cref="ValidUntil"/> / <see cref="Status"/>,
    /// not by a visit count. <see cref="RemainingVisits"/> is not meaningful for an unlimited
    /// membership (held at 0) and never gates consumption.
    /// </summary>
    public bool IsUnlimited { get; private set; }

    public MembershipStatus Status { get; private set; }
    public DateTimeOffset ValidFrom { get; private set; }
    public DateTimeOffset ValidUntil { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();


    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core for materialization.
    private Membership() { }

    private Membership(
        MembershipId id,
        TenantId tenantId,
        MembershipClientId clientId,
        string planName,
        int visits,
        bool isUnlimited,
        DateTimeOffset validFrom,
        DateTimeOffset validUntil)
    {
        Id = id;
        TenantId = tenantId;
        ClientId = clientId;
        PlanName = planName;
        RemainingVisits = visits;
        IsUnlimited = isUnlimited;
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
        DateTimeOffset validUntil,
        bool isUnlimited = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(planName);

        // Unlimited memberships ignore the visit count; count-based ones must have at least one visit.
        if (!isUnlimited && visits <= 0)
            throw new InvalidOperationException("membership.visits_invalid");

        if (validUntil <= validFrom)
            throw new InvalidOperationException("membership.invalid_validity_period");

        var initialVisits = isUnlimited ? 0 : visits;
        var membership = new Membership(
            MembershipId.New(), tenantId, clientId, planName, initialVisits, isUnlimited, validFrom, validUntil);
        membership._events.Add(new MembershipActivated(
            tenantId, membership.Id, clientId, planName, initialVisits, validFrom, validUntil, DateTimeOffset.UtcNow));
        return membership;
    }

    // Edit an existing membership's admin-editable fields (#1414): plan name, the visit balance, the
    // unlimited flag, and the validity window. Re-runs the same invariants Create enforces — a plan
    // name, a positive visit count for count-based plans, and a valid window — so editing can never move
    // a membership into a state the create path would have rejected. Consumption bookkeeping (the
    // consumed-attendance set) is untouched. An expired membership is terminal and cannot be edited.
    public void UpdateDetails(
        string planName,
        int visits,
        bool isUnlimited,
        DateTimeOffset validFrom,
        DateTimeOffset validUntil)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(planName);

        if (Status == MembershipStatus.Expired)
            throw new InvalidOperationException("membership.already_expired");

        if (!isUnlimited && visits <= 0)
            throw new InvalidOperationException("membership.visits_invalid");

        if (validUntil <= validFrom)
            throw new InvalidOperationException("membership.invalid_validity_period");

        PlanName = planName.Trim();
        IsUnlimited = isUnlimited;
        RemainingVisits = isUnlimited ? 0 : visits;
        ValidFrom = validFrom;
        ValidUntil = validUntil;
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

        // Unlimited: bounded only by validity/status above — never decrement, still record the visit.
        if (!IsUnlimited)
        {
            if (RemainingVisits <= 0)
                throw new InvalidOperationException("membership.visits_exhausted");

            RemainingVisits -= 1;
        }

        _consumedAttendances.Add(attendanceId);
        _events.Add(new VisitConsumed(TenantId, Id, attendanceId, bookingId, RemainingVisits, now));
        return true;
    }

    public bool IsValidAt(DateTimeOffset now) =>
        Status == MembershipStatus.Active && now >= ValidFrom && now <= ValidUntil && (IsUnlimited || RemainingVisits > 0);
}
