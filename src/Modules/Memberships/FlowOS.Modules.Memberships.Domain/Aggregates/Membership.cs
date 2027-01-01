// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Memberships.Domain.Aggregates;

public sealed class Membership : ITenantOwned, IHasDomainEvents
{
    /// <summary>The <c>plan_name</c> column's <c>varchar(128)</c>; the persistence mapping and <see cref="EnsurePlanName"/> both read it so they cannot drift.</summary>
    public const int PlanNameMaxLength = 128;

    /// <summary>#7332 (D15-S3, DEC-215) — «закінчується» by visits: a count-based membership with this many visits or fewer left.</summary>
    public const int ExpiringVisitsThreshold = 1;

    /// <summary>#7332 (D15-S3, DEC-215) — «закінчується» by date: the last valid day is this many days away or fewer.</summary>
    public const int ExpiringDaysThreshold = 7;

    // D52-X44 (#13219, owner 19.12) — the holder is told later than the studio: 1–2 visits or 3 days left.
    public const int HolderEndingVisitsThreshold = 2;
    public const int HolderEndingDaysThreshold = 3;

    /// <summary>DEC-451 (#13667) — the most people one membership can serve, the owner included.</summary>
    public const int MaxSeats = 50;

    private readonly List<object> _events = [];
    // #3093 — a LIST of a mapped value type, not a HashSet<Guid>. EF maps this to its own table with a
    // composite key (membership, attendance), so the uniqueness lives in the DATABASE. The HashSet it
    // replaces was mapped by nothing: it emptied on every reload, so the idempotency documented on
    // TryConsumeVisit did not survive a retry or a redelivered event — the exact case it guards. It was
    // also not concurrency-safe, so two simultaneous consumptions of the same attendance both passed.
    // A membership holds tens of visits, so the linear scan here is not worth a second index.
    private readonly List<ConsumedVisit> _consumedVisits = [];

    /// <summary>#3093 — the attendances that have already drawn a visit. Persisted; see <see cref="ConsumedVisit"/>.</summary>
    public IReadOnlyCollection<ConsumedVisit> ConsumedVisits => _consumedVisits.AsReadOnly();

    private readonly List<MembershipMember> _members = [];

    /// <summary>DEC-451 — the people besides the owner who draw from this membership. The owner (<see cref="ClientId"/>) is never in the list.</summary>
    public IReadOnlyCollection<MembershipMember> Members => _members.AsReadOnly();

    /// <summary>DEC-451 — how many people the membership serves, the owner included. 1 is a personal one.</summary>
    public int Seats { get; private set; } = 1;

    /// <summary>DEC-451 — may hold a child without an account (a family plan).</summary>
    public bool AllowsChildren { get; private set; }

    public bool IsShared => Seats > 1;

    public bool IsUsedBy(MembershipClientId clientId) => ClientId == clientId || _members.Any(m => m.ClientId == clientId);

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

    /// <summary>
    /// #6770 — copied from <see cref="MembershipPlan.CoversIndividualSessions"/> at issue time, like every
    /// other term here: a membership holds no reference back to its plan, so what the plan says TODAY is
    /// not what this one entitles. False for one issued with no plan (an admin-created membership), which
    /// is the conservative reading.
    /// </summary>
    public PlanScope Scope { get; private set; }

    /// <summary>The Individual bit of <see cref="Scope"/> (#7409).</summary>
    public bool CoversIndividualSessions => Scope.HasFlag(PlanScope.Individual);

    public MembershipStatus Status { get; private set; }
    public DateTimeOffset ValidFrom { get; private set; }
    public DateTimeOffset ValidUntil { get; private set; }

    /// <summary>
    /// #3744 — when this membership was acquired. A genuine MOMENT, deliberately unlike
    /// <see cref="ValidFrom"/>/<see cref="ValidUntil"/>, which are day LABELS (#3066) normalised to a day
    /// boundary. It is never normalised, and it is not a validity boundary — it orders acquisitions.
    ///
    /// <para><b>It exists to break one tie, and only that one.</b> Consumption draws from the membership
    /// expiring soonest (owner ruling 2026-07-20). That comparison is over a DATE, so two memberships
    /// expiring on the same DAY were not ordered by it at all: the stable sort fell through to the
    /// repository's <c>OrderBy(m =&gt; m.Id)</c> — a raw Guid comparison, which is arbitrary, unexplainable to
    /// the person it charges, and could pick differently for two clients in identical situations.</para>
    ///
    /// <para><b>Rows created before this field existed carry a BACKFILL, not a measurement</b> (#3744,
    /// owner ruling): their purchase moment is unrecoverable, and the migration seeds them from
    /// <c>valid_from</c> as the only available proxy. That proxy is a label a human typed, so a
    /// back-dated membership sorts as though it were acquired earlier than one genuinely bought before it.
    /// Stated here rather than in the migration alone, because the value looks like a measurement
    /// afterwards and nothing in the column distinguishes the two.</para>
    /// </summary>
    public DateTimeOffset PurchasedAt { get; private set; }

    // DEC-418 (#10847) — the pause allowance copied from the plan at issue time. null = no rule (a membership issued before it,
    // or by an admin by hand): a pause neither has a limit nor moves the term, exactly as before. 0 = the plan sells no pause.
    public int? PauseDaysAllowed { get; private set; }

    // Calendar days of pause already granted to the term, and the day the current pause began (null when not paused).
    public int PauseDaysUsed { get; private set; }

    public DateOnly? PausedSince { get; private set; }

    // DEC-419 (#10848) — non-null while the term is still open: the membership was sold on a first-visit plan and no visit has
    // been consumed yet. The value is the latest day the term may start; the stored window is the widest it could end with.
    public DateOnly? TermStartLatestOn { get; private set; }

    /// <summary>The kind (plan) this membership was issued from or bought as — a label for «N активних» on the kinds list, never a live link: the terms are copied, so changing or retiring the kind changes nothing here (#10946). Null for a membership with no kind (a typed «Свій варіант», a reward, a free class) and for every one stored before this existed.</summary>
    public Guid? SourcePlanId { get; private set; }

    public bool IsTermOpen => TermStartLatestOn is not null;

    public int? PauseDaysRemaining => PauseDaysAllowed is { } allowed ? Math.Max(0, allowed - PauseDaysUsed) : null;

    /// <summary>
    /// #3066 — a membership's boundaries are DATES, not moments. Nothing in the product expresses a
    /// membership expiring at a time of day. Comparing them as instants is what lost the customer the final
    /// day they paid for — «until 20 August» stored midnight, and <c>now &lt;= ValidUntil</c> made it invalid
    /// from 00:00 on the 20th.
    ///
    /// <para>Reading the UTC date component is safe because <see cref="NormaliseToDayBoundary"/> guarantees
    /// it (#3075) — the aggregate enforces that precondition rather than assuming its callers honour it.
    /// This is deliberately NOT the studio-zone conversion #3058 applies to slots — a slot is a moment and
    /// must be converted; a membership boundary is a label that was never in any zone, so converting it
    /// could only move it.</para>
    ///
    /// <para><b>#3084 — what this comment used to claim, and why the correction matters.</b> It said "the
    /// admin form collects a date, and the time component is always zero", offering that as the reason
    /// reading the UTC date component is safe. The first clause is true of the FORM and false of the
    /// system: <c>POST /memberships</c> takes both boundaries straight from the request body as raw
    /// <see cref="DateTimeOffset"/> values, so any time of day and any offset can arrive. A stored row
    /// found in a live database read <c>2026-08-15 20:03:44+00</c> — not midnight, and not from the form.
    ///
    /// The guarantee is therefore the NORMALISATION, never an assumption about callers. Stated because the
    /// old wording invited exactly the wrong repair: someone trusting "callers always send midnight" could
    /// remove the normalisation as redundant, and every existing test would stay green while the API path
    /// silently reverted to storing whatever it was handed.</para>
    /// </summary>
    public DateOnly ValidFromDate => DateOnly.FromDateTime(ValidFrom.UtcDateTime);

    /// <inheritdoc cref="ValidFromDate"/>
    public DateOnly ValidUntilDate => DateOnly.FromDateTime(ValidUntil.UtcDateTime);

    /// <summary>
    /// #3075 — collapses a boundary to the calendar day its caller expressed, stored as midnight UTC.
    ///
    /// <para>Before this, <see cref="ValidUntilDate"/> was correct only WHILE every caller happened to pass
    /// a zero offset, which held solely because the admin form parses with <c>AssumeUniversal</c>. A single
    /// caller passing <c>2026-08-20T00:00+03:00</c> would have made <c>UtcDateTime</c> the 19th and lost the
    /// customer their last day — the exact defect #3066 fixed, returning by the exact mechanism #3066 named.
    /// A doc-comment was the only thing preventing it.</para>
    ///
    /// <para><b>It must read <see cref="DateTimeOffset.Date"/>, never <c>UtcDateTime.Date</c>.</b> This is
    /// the one line where this fix can silently become a worse version of the bug it removes: for
    /// <c>2026-08-20T00:00+03:00</c>, <c>.Date</c> is the 20th — the day the operator chose — while
    /// <c>UtcDateTime.Date</c> is the 19th. Normalising on the latter would not merely preserve the defect,
    /// it would make it IRREVERSIBLE: today a shifted boundary is at least still recoverable from the
    /// instant, but once the shifted day is written to disk no later read can recover it.</para>
    /// </summary>
    private static DateTimeOffset NormaliseToDayBoundary(DateTimeOffset boundary) =>
        new(boundary.Date, TimeSpan.Zero);

    // DEC-405 (#10302) — the cancelled-class booking this membership was made from, null for every other one.
    // Unique per (tenant, booking), so a redelivered cancellation cannot make a second one.
    public Guid? SourceBookingId { get; private set; }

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
        DateTimeOffset validUntil,
        DateTimeOffset purchasedAt,
        PlanScope scope,
        Guid? sourceBookingId)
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
        PurchasedAt = purchasedAt;
        Scope = scope;
        SourceBookingId = sourceBookingId;
    }

    // The name is free-typed through POST /memberships. A blank one used to surface as ArgumentException and an
    // over-long one as Npgsql 22001 at SaveChanges; neither is a domain error the middleware can map to a field.
    // Checked and returned TRIMMED, because the trimmed value is what is stored.
    private static string EnsurePlanName(string planName)
    {
        var trimmed = planName?.Trim() ?? string.Empty;
        if (trimmed.Length == 0 || trimmed.Length > PlanNameMaxLength)
            throw new InvalidOperationException("membership.plan_name_invalid");

        return trimmed;
    }

    public static Membership Create(
        TenantId tenantId,
        MembershipClientId clientId,
        string planName,
        int visits,
        DateTimeOffset validFrom,
        DateTimeOffset validUntil,
        bool isUnlimited = false,
        DateTimeOffset? purchasedAt = null,
        PlanScope scope = PlanScopes.Default,
        Guid? sourceBookingId = null,
        int? pauseDaysAllowed = null,
        DateOnly? termStartLatestOn = null,
        Guid? sourcePlanId = null,
        int seats = 1,
        bool allowsChildren = false)
    {
        planName = EnsurePlanName(planName);
        if (pauseDaysAllowed is < 0 or > MembershipPlan.PauseDaysMax)
            throw new InvalidOperationException("membership.plan_pause_invalid");

        // Unlimited memberships ignore the visit count; count-based ones must have at least one visit.
        if (!isUnlimited && visits <= 0)
            throw new InvalidOperationException("membership.visits_invalid");

        // #3075 — normalise BEFORE the invariant, so the guard and the stored value agree on which days
        // these are. Checking a raw offset-carrying value and then storing a normalised one would let a
        // window pass validation as one range and persist as another.
        validFrom = NormaliseToDayBoundary(validFrom);
        validUntil = NormaliseToDayBoundary(validUntil);

        // #3066 — a window is a range of DAYS, so it is invalid only when it ends on an EARLIER day than it
        // starts. The instant comparison this replaces (`validUntil <= validFrom`) rejected a same-day
        // membership outright: both ends land on midnight of one date, so a one-day pass — a drop-in day
        // pass is an ordinary thing to sell — was unrepresentable rather than merely unused.
        if (validUntil < validFrom)
            throw new InvalidOperationException("membership.invalid_validity_period");

        if (seats is < 1 or > MaxSeats)
            throw new InvalidOperationException("membership.seats_invalid");

        if (allowsChildren && seats == 1)
            throw new InvalidOperationException("membership.seats_invalid");

        var initialVisits = isUnlimited ? 0 : visits;
        // #3744 — the parameter is a CLOCK, not a business value, so defaulting it is not the kind of
        // silent default #3642 forbids: every caller means "now", and tests need to fix it to assert an
        // acquisition ORDER, which is unobservable when two rows are created in the same millisecond.
        var membership = new Membership(
            MembershipId.New(), tenantId, clientId, planName, initialVisits, isUnlimited, validFrom, validUntil,
            purchasedAt ?? DateTimeOffset.UtcNow, PlanScopes.Ensure(scope), sourceBookingId);
        membership.PauseDaysAllowed = pauseDaysAllowed;
        membership.TermStartLatestOn = termStartLatestOn;
        membership.SourcePlanId = sourcePlanId;
        membership.Seats = seats;
        membership.AllowsChildren = allowsChildren;
        membership._events.Add(new MembershipActivated(
            tenantId, membership.Id, clientId, planName, initialVisits, validFrom, validUntil, DateTimeOffset.UtcNow));
        return membership;
    }

    // Edit an existing membership's admin-editable fields (#1414): plan name, the visit balance, the
    // unlimited flag, and the validity window. Re-runs the same invariants Create enforces — a plan
    // name, a positive visit count for count-based plans, and a valid window — so editing can never move
    // a membership into a state the create path would have rejected. Consumption bookkeeping (the
    // consumed-attendance set) is untouched.
    public void UpdateDetails(
        string planName,
        int visits,
        bool isUnlimited,
        DateTimeOffset validFrom,
        DateTimeOffset validUntil)
    {
        planName = EnsurePlanName(planName);

        if (!isUnlimited && visits <= 0)
            throw new InvalidOperationException("membership.visits_invalid");

        // Same normalisation and day-range rule as Create (#3066, #3075) — editing must not be able to
        // reject a window the create path accepts, nor store one in a different shape.
        validFrom = NormaliseToDayBoundary(validFrom);
        validUntil = NormaliseToDayBoundary(validUntil);

        if (validUntil < validFrom)
            throw new InvalidOperationException("membership.invalid_validity_period");

        // An admin who sets the window by hand has decided it: an open first-visit term is closed (DEC-419).
        TermStartLatestOn = null;
        PlanName = planName;
        IsUnlimited = isUnlimited;
        RemainingVisits = isUnlimited ? 0 : visits;
        ValidFrom = validFrom;
        ValidUntil = validUntil;
    }

    // #7486 / DEC-277 item 5 — the host merged two clients of the space: a membership of the retired client belongs to the survivor.
    // Nothing else about it changes (visits, validity, consumed visits), and a membership already on the survivor is a no-op.
    public void MoveToClient(MembershipClientId survivorClientId, DateTimeOffset now)
    {
        if (ClientId == survivorClientId)
            return;

        var retired = ClientId;
        ClientId = survivorClientId;
        _events.Add(new MembershipMovedOnClientMerge(TenantId, Id, survivorClientId, retired, now));
    }

    // DEC-451 — the owner or the space adds a person. Who may ask is the application's question; the seats and the child rule are here.
    public void AddMember(MembershipClientId clientId, bool isChild, DateTimeOffset now)
    {
        if (IsShared && IsUsedBy(clientId))
            throw new InvalidOperationException("membership.member_exists");

        EnsureRoomFor(isChild);
        _members.Add(new MembershipMember(clientId, isChild, now));
        _events.Add(new MembershipMemberAdded(TenantId, Id, clientId, now));
    }

    // Asked on its own before a child's client card is made, so a refusal leaves no card behind.
    public void EnsureRoomFor(bool isChild)
    {
        if (!IsShared)
            throw new InvalidOperationException("membership.not_shared");

        if (isChild && !AllowsChildren)
            throw new InvalidOperationException("membership.children_not_allowed");

        if (_members.Count + 1 >= Seats)
            throw new InvalidOperationException("membership.members_full");
    }

    // DEC-451 — visits already drawn are not returned.
    public void RemoveMember(MembershipClientId clientId, DateTimeOffset now)
    {
        var member = _members.FirstOrDefault(m => m.ClientId == clientId)
            ?? throw new InvalidOperationException("membership.member_not_found");

        _members.Remove(member);
        _events.Add(new MembershipMemberRemoved(TenantId, Id, clientId, now));
    }

    // #7486 — the merge of two clients, over everything that names a client here: the owner, a member and the drawn visits. A survivor
    // who is already on the membership keeps their one seat.
    public void ReplaceClient(MembershipClientId retiredClientId, MembershipClientId survivorClientId, DateTimeOffset now)
    {
        if (retiredClientId == survivorClientId)
            return;

        // The owner's own visits are stored as null, so a member who is (or becomes) the owner leaves them that way.
        var survivorOwns = ClientId == survivorClientId || ClientId == retiredClientId;
        foreach (var visit in _consumedVisits.Where(v => v.MemberClientId == retiredClientId.Value || (survivorOwns && v.MemberClientId == survivorClientId.Value)))
            visit.MoveTo(survivorOwns ? null : survivorClientId.Value);

        var retired = _members.FirstOrDefault(m => m.ClientId == retiredClientId);
        if (retired is not null)
        {
            _members.Remove(retired);
            if (!IsUsedBy(survivorClientId))
                _members.Add(new MembershipMember(survivorClientId, retired.IsChild, retired.AddedAt));
        }

        if (ClientId != retiredClientId)
            return;

        var survivor = _members.FirstOrDefault(m => m.ClientId == survivorClientId);
        if (survivor is not null)
            _members.Remove(survivor);

        MoveToClient(survivorClientId, now);
    }

    // DEC-418 (#10847): a membership with a pause allowance refuses a pause once the allowance is used up or its term is over, and
    // remembers the STUDIO's day the pause began (#3066 — a day here is the studio's, never UTC) so Resume can extend the term by
    // the days actually paused. `studioToday` is required exactly then; a membership with no rule ignores it, as before.
    public void Suspend(string reasonCode, DateOnly? studioToday = null, DateTimeOffset? now = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);

        if (Status == MembershipStatus.Suspended)
            return;

        if (PauseDaysAllowed is not null)
        {
            ArgumentNullException.ThrowIfNull(studioToday);
            if (HasLapsedOn(studioToday.Value))
                throw new InvalidOperationException("membership.expired");
            if (PauseDaysRemaining <= 0)
                throw new InvalidOperationException("membership.pause_not_allowed");

            PausedSince = studioToday;
        }

        Status = MembershipStatus.Suspended;
        _events.Add(new MembershipSuspended(TenantId, Id, reasonCode, now ?? DateTimeOffset.UtcNow));
    }

    // #8676 — the way back from Suspend (INV-MEM-002 «until unfrozen»). Only the status moves: the window keeps
    // running, the balance and consumed visits are untouched, and a membership resumed after its last valid
    // day is Active by status and unusable by IsValidOn: expiry is read from ValidUntil, never stored.
    public void Resume(DateTimeOffset now, DateOnly? studioToday = null)
    {
        if (Status == MembershipStatus.Active)
            return;

        Status = MembershipStatus.Active;

        // DEC-418 (#10847) — the pause is paid back to the term: it moves ValidUntil later by the studio's calendar days actually
        // paused, capped at what is left of the allowance (a pause longer than that gives back only the allowance). Only a
        // membership with a rule does this; one without keeps today's behaviour, where the window runs through the pause.
        var grantedDays = 0;
        if (PausedSince is { } since && PauseDaysRemaining is { } remaining)
        {
            ArgumentNullException.ThrowIfNull(studioToday);
            var pausedDays = Math.Max(0, studioToday.Value.DayNumber - since.DayNumber);
            grantedDays = Math.Min(pausedDays, remaining);
        }

        PausedSince = null;
        if (grantedDays > 0)
        {
            var previous = ValidUntil;
            ValidUntil = ValidUntil.AddDays(grantedDays);
            PauseDaysUsed += grantedDays;
            _events.Add(new MembershipExtended(TenantId, Id, previous, ValidUntil, now));
        }

        _events.Add(new MembershipResumed(TenantId, Id, now, grantedDays));
    }

    // #7601 — «Продовжити»: moves the last valid day LATER. Only the end moves: the start, the balance and the
    // consumed visits are untouched, and the status is too — a suspended membership stays suspended (extending
    // is how a pause is paid back; ending it is Resume's job). A lapsed one is revived by it, because expiry is
    // read from ValidUntil and never stored (#8655). A same-or-earlier day is refused rather than ignored: a
    // «Продовжити» that shortens or does nothing would report success for a change that did not happen.
    public void Extend(DateTimeOffset newValidUntil, DateTimeOffset now)
    {
        newValidUntil = NormaliseToDayBoundary(newValidUntil);

        if (newValidUntil <= ValidUntil)
            throw new InvalidOperationException("membership.extension_not_later");

        var previous = ValidUntil;
        ValidUntil = newValidUntil;
        _events.Add(new MembershipExtended(TenantId, Id, previous, newValidUntil, now));
    }

    /// <summary>
    /// Consumes one visit for a given attendance. Idempotent — the same attendanceId is never consumed twice.
    /// Returns false when the attendance was already consumed (idempotent duplicate); throws on invariant violations.
    /// </summary>
    /// <param name="studioDate">
    /// The studio-calendar day the visit is drawn on (#3066). Separate from <paramref name="now"/> on
    /// purpose: expiry is a question about a DAY, while the recorded visit is a genuine MOMENT.
    /// </param>
    /// <param name="visitor">
    /// DEC-451 — whose attendance draws, when the caller knows. Checked for a shared membership only: a personal one is drawn as before.
    /// </param>
    public bool TryConsumeVisit(Guid attendanceId, Guid bookingId, DateOnly studioDate, DateTimeOffset now, MembershipClientId? visitor = null)
    {
        if (_consumedVisits.Any(c => c.AttendanceId == attendanceId))
            return false;

        if (IsShared && visitor is { } person && !IsUsedBy(person))
            throw new InvalidOperationException("membership.not_a_member");

        if (HasLapsedOn(studioDate))
            throw new InvalidOperationException("membership.expired");

        if (Status == MembershipStatus.Suspended)
            throw new InvalidOperationException("membership.frozen");

        if (!IsUnlimited && RemainingVisits <= 0)
            throw new InvalidOperationException("membership.visits_exhausted");

        // Status, upper bound and balance are settled above, so only a day before ValidFrom can fail here.
        if (!IsValidOn(studioDate))
            throw new InvalidOperationException("membership.not_yet_valid");

        // Unlimited: bounded only by validity/status above — never decrement, still record the visit.
        if (!IsUnlimited)
            RemainingVisits -= 1;

        // Null is the owner's own visit, and every visit drawn before members existed.
        var member = IsShared && visitor is { } guest && guest != ClientId ? guest.Value : (Guid?)null;
        _consumedVisits.Add(new ConsumedVisit(attendanceId, member));
        _events.Add(new VisitConsumed(TenantId, Id, attendanceId, bookingId, RemainingVisits, now));
        FixTermAt(studioDate, now);
        return true;
    }

    // #14053 — «came» was taken off after the close: the visit drawn for that attendance goes back. Idempotent; false when this membership drew nothing for it.
    // shortcut: a term the returned visit fixed stays fixed (DEC-419 keeps no record of the open window) — revisit if a first visit is taken back often.
    public bool ReturnVisit(Guid attendanceId, DateTimeOffset now)
    {
        if (_consumedVisits.FirstOrDefault(c => c.AttendanceId == attendanceId) is not { } visit)
            return false;

        _consumedVisits.Remove(visit);
        if (!IsUnlimited)
            RemainingVisits += 1;

        _events.Add(new VisitReturned(TenantId, Id, attendanceId, RemainingVisits, now));
        return true;
    }

    /// <summary>
    /// #3066 — is this membership usable on a given day of the studio's calendar? The caller supplies that
    /// date because the domain holds no timezone: "today" is a question only the composition root can
    /// answer (see <c>StudioTime.Today</c>), and a UTC "today" is the wrong day for three hours every
    /// evening in Kyiv.
    /// </summary>
    // DEC-419 (#10848) — the first consumed visit fixes an open term: it starts on the visit's day, and the end moves in by the
    // grace days that were not used (latest start − visit day), so any extension or pause already added to the end is kept. A
    // visit after the latest start day finds the term already fixed by the calendar — the window stays as it is.
    private void FixTermAt(DateOnly studioDate, DateTimeOffset now)
    {
        if (TermStartLatestOn is not { } latest)
            return;

        TermStartLatestOn = null;
        if (studioDate > latest)
            return;

        ValidFrom = NormaliseToDayBoundary(new DateTimeOffset(studioDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero));
        ValidUntil = ValidUntil.AddDays(-(latest.DayNumber - studioDate.DayNumber));
        _events.Add(new MembershipTermFixed(TenantId, Id, ValidFrom, ValidUntil, now));
    }

    public bool IsValidOn(DateOnly studioDate) =>
        Status == MembershipStatus.Active
        && studioDate >= ValidFromDate
        && studioDate <= ValidUntilDate
        && (IsUnlimited || RemainingVisits > 0);

    // Expiry is derived, not stored (#8655): a membership is past its term when the studio's day is after
    // ValidUntilDate, whatever its Status says. Readers that must tell a lapsed membership from a spent or
    // suspended one ask this; readers that only need «usable today» ask IsValidOn.
    public bool HasLapsedOn(DateOnly studioDate) => studioDate > ValidUntilDate;

    // #7332 — the ONE rule behind «Закінчується» / «Продовжити» (D15-S3): a membership that can still be used
    // today and is about to run out, by visits (count-based only — an unlimited one has no balance) or by days.
    // IsValidOn already refuses a suspended, lapsed, not-yet-started or spent membership, so none of those is
    // «expiring»: a pause is not an ending, and a lapsed one needs a new purchase or an Extend, not a reminder.
    public bool IsEndingForHolderOn(DateOnly studioToday) =>
        IsValidOn(studioToday)
        && ((!IsUnlimited && RemainingVisits <= HolderEndingVisitsThreshold)
            || ValidUntilDate.DayNumber - studioToday.DayNumber <= HolderEndingDaysThreshold);

    public bool IsExpiringOn(DateOnly studioToday) =>
        IsValidOn(studioToday)
        && ((!IsUnlimited && RemainingVisits <= ExpiringVisitsThreshold)
            || ValidUntilDate.DayNumber - studioToday.DayNumber <= ExpiringDaysThreshold);
}
