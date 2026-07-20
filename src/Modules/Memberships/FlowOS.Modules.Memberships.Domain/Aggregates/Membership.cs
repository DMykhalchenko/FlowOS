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

    /// <summary>
    /// #3066 — a membership's boundaries are DATES, not moments. Nothing in the product expresses a
    /// membership expiring at a time of day: the admin form collects a date, and the time component is
    /// always zero. Comparing them as instants is what lost the customer the final day they paid for —
    /// «until 20 August» stored midnight, and <c>now &lt;= ValidUntil</c> made it invalid from 00:00 on the
    /// 20th.
    ///
    /// <para>The date component is authoritative, and it is read from <see cref="DateTimeOffset.UtcDateTime"/>
    /// because that is how these rows are written: the admin form parses the typed date with
    /// <c>AssumeUniversal</c>, so "2026-08-20" is stored as <c>2026-08-20T00:00Z</c> and the UTC date
    /// component IS the calendar date the operator chose. This is deliberately NOT the studio-zone
    /// conversion #3058 applies to slots — a slot is a moment and must be converted; a membership boundary
    /// is a label that was never in any zone. Converting it would move it to the 19th.</para>
    /// </summary>
    public DateOnly ValidFromDate => DateOnly.FromDateTime(ValidFrom.UtcDateTime);

    /// <inheritdoc cref="ValidFromDate"/>
    public DateOnly ValidUntilDate => DateOnly.FromDateTime(ValidUntil.UtcDateTime);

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

        // #3066 — a window is a range of DAYS, so it is invalid only when it ends on an EARLIER day than it
        // starts. The instant comparison this replaces (`validUntil <= validFrom`) rejected a same-day
        // membership outright: both ends land on midnight of one date, so a one-day pass — a drop-in day
        // pass is an ordinary thing to sell — was unrepresentable rather than merely unused.
        if (DateOnly.FromDateTime(validUntil.UtcDateTime) < DateOnly.FromDateTime(validFrom.UtcDateTime))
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

        // Same day-range rule as Create (#3066) — editing must not be able to reject a window the create
        // path accepts.
        if (DateOnly.FromDateTime(validUntil.UtcDateTime) < DateOnly.FromDateTime(validFrom.UtcDateTime))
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
    /// <param name="studioDate">
    /// The studio-calendar day the visit is drawn on (#3066). Separate from <paramref name="now"/> on
    /// purpose: expiry is a question about a DAY, while the recorded visit is a genuine MOMENT.
    /// </param>
    public bool TryConsumeVisit(Guid attendanceId, Guid bookingId, DateOnly studioDate, DateTimeOffset now)
    {
        if (_consumedAttendances.Contains(attendanceId))
            return false;

        if (Status == MembershipStatus.Expired || studioDate > ValidUntilDate)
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

    /// <summary>
    /// #3066 — is this membership usable on a given day of the studio's calendar? The caller supplies that
    /// date because the domain holds no timezone: "today" is a question only the composition root can
    /// answer (see <c>StudioTime.Today</c>), and a UTC "today" is the wrong day for three hours every
    /// evening in Kyiv.
    /// </summary>
    public bool IsValidOn(DateOnly studioDate) =>
        Status == MembershipStatus.Active
        && studioDate >= ValidFromDate
        && studioDate <= ValidUntilDate
        && (IsUnlimited || RemainingVisits > 0);
}
