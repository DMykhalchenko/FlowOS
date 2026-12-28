// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Aggregates;

/// <summary>
/// #3729 — the reusable, priced, sellable catalog entry a client buys (#3642). A plan is a TEMPLATE;
/// <see cref="Membership"/> is the entitlement issued from it.
///
/// <para><b>Why the price lives here and never on <see cref="Membership"/>.</b>
/// <c>docs/patterns/payment-patterns.md</c> §Entitlement Mapping (RES-S4-3) requires Memberships to hold
/// a RIGHT to future service, not a money balance — a membership that carried an amount would be
/// quasi-currency, which is the Article II non-convertibility risk that section exists to prevent. A plan
/// carries a PRICE TAG, which is a different thing: it is what the catalog asks, not what anyone holds.
/// So the money stops at this aggregate, and what crosses into <see cref="Membership"/> is visits and
/// days. Stated because the obvious next step — copying <see cref="PriceKopecks"/> onto the issued
/// membership "so the receipt has it" — is the exact move that section forbids; the amount belongs on the
/// Payments-module record of the purchase.</para>
/// </summary>
public sealed class MembershipPlan : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];

    /// <summary>Matches the <c>name</c> column's <c>varchar(128)</c>; see the guard in <c>EnsureSellable</c>.</summary>
    private const int NameMaxLength = 128;

    /// <summary>#8679 — a sanity bound on the price of a plan, in kopecks (a million hryvnias): a typo's extra zeroes must not reach a checkout and a payment provider.</summary>
    public const long PriceKopecksMax = 100_000_000;

    /// <summary>D21-M2 / D21-K5 (DEC-252) — a count-based plan sells from one to this many visits.</summary>
    public const int VisitCountMax = 100;

    /// <summary>
    /// D21-M2 / D21-K5 (DEC-252) — a plan is valid for one to this many days (it was ten years, a sanity bound).
    ///
    /// <para>The bound is also what keeps a mistyped value from being STORABLE: a plan of 99999999 days would be created
    /// and saved, and <see cref="ValidityWindowFrom"/> would then throw on every later purchase from it (#3733/#3736/#3737),
    /// far from the admin form that caused it.</para>
    ///
    /// <para>Applied on creation and when the field is edited, never on read: a stored plan of 400 days stays readable
    /// and sellable until its own field is edited (<see cref="UpdateDetails"/>).</para>
    /// </summary>
    public const int ValidityDaysMax = 365;

    /// <summary>DEC-418 (#10847) — a plan's pause allowance is zero to this many days (a pause is a break inside a term of at most a year).</summary>
    public const int PauseDaysMax = 365;

    /// <summary>DEC-419 (#10848) — the latest a first-visit term may start is one to this many days after the purchase day.</summary>
    public const int FirstVisitStartDaysMax = 60;

    /// <summary>#10850 — the longest «Умови користування» text of a plan, in characters of the trimmed value (a page of conditions, not a contract).</summary>
    public const int TermsTextMaxLength = 2000;

    public MembershipPlanId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public string Name { get; private set; } = string.Empty;

    /// <summary>
    /// Visits granted by a membership issued from this plan. Not meaningful when
    /// <see cref="IsUnlimited"/> (held at 0), mirroring <see cref="Membership.RemainingVisits"/>.
    /// </summary>
    public int VisitCount { get; private set; }

    /// <inheritdoc cref="Membership.IsUnlimited"/>
    public bool IsUnlimited { get; private set; }

    /// <summary>
    /// How many calendar days a membership issued from this plan is valid for, counted INCLUSIVELY from
    /// its first day. See <see cref="ValidityWindowFrom"/> for what that means at the boundary — the
    /// off-by-one there is the whole reason this is not a caller's arithmetic.
    ///
    /// <para>Required and explicitly supplied on every plan. There is deliberately no default anywhere in
    /// this aggregate (Yoda's correction on #3642, 2026-08-06): a plausible-looking fallback such as 30
    /// days is indistinguishable from a deliberate choice once stored, so a plan created from an
    /// incomplete form would sell a validity nobody picked and nothing would ever report it.</para>
    /// </summary>
    public int ValidityDays { get; private set; }

    /// <summary>Price in kopecks (UAH, single-currency platform) — see <c>Money</c> in BuildingBlocks.</summary>
    public long PriceKopecks { get; private set; }

    /// <summary>
    /// Whether the plan is currently offered for sale. A bool rather than a status enum because a catalog
    /// entry has no lifecycle beyond "offered / withdrawn" (mirrors Shop's <c>Product.IsAvailable</c> and
    /// Gamification's <c>Reward.IsActive</c>); <see cref="MembershipStatus"/> is a LIFECYCLE and belongs to
    /// the issued membership, not to the template.
    /// </summary>
    public bool IsActive { get; private set; }

    /// <summary>
    /// Whether a membership issued from this plan may pay for an INDIVIDUAL (one-to-one) session (#6770,
    /// owner decision 4 on #6763). False means such a session is never drawn from it.
    ///
    /// <para>Defaults to false everywhere, and that default is the safe direction rather than a plausible
    /// guess (contrast <see cref="ValidityDays"/>): a plan authored before this existed, or by a caller
    /// that never heard of it, must not start covering one-to-one sessions the studio never priced into it.
    /// Like the rest of the plan's terms it is COPIED onto the membership at issue time, so flipping it
    /// later changes what the next buyer gets and never what someone already holds.</para>
    /// </summary>
    public PlanScope Scope { get; private set; }

    /// <summary>
    /// DEC-418 (#10847) — how many days a membership issued from this plan may be paused, and so how far a pause moves its term.
    /// null = no rule (every plan stored before this, and any plan nobody set): a pause is unlimited and does not move the term,
    /// as before. 0 = the plan sells no pause. Copied onto the purchase and the membership like every other term.
    /// </summary>
    public int? PauseDaysAllowed { get; private set; }

    /// <summary>
    /// DEC-419 (#10848) — when the term starts. null = from the day of purchase (every plan stored before this). N = from the
    /// first visit, but no later than N days after the purchase day: the term is fixed at the first consumed visit, or on day N
    /// if there is none. Copied onto the purchase and the membership like every term.
    /// </summary>
    public int? FirstVisitStartWithinDays { get; private set; }

    /// <summary>
    /// D52-X39 / DEC-426 (#11551) — «Можна купити в подарунок»: null = the plan is not sold as a gift (every plan stored before this), N = it is, and a gift of it can be activated for N months.
    /// Not a term of the membership: nothing of it is copied onto what a gift is activated into.
    /// </summary>
    public int? GiftValidMonths { get; private set; }

    /// <summary>
    /// #10850 (owner 2026-11-18) — the studio's own «Умови користування» for THIS plan: plain text the buyer reads before paying.
    /// null = the plan has none (every plan stored before this). Copied onto the purchase at request time, so a later edit
    /// changes what the next buyer reads and never what someone agreed to.
    /// </summary>
    public string? TermsText { get; private set; }

    /// <summary>DEC-451 (#13667) — how many people a membership of this plan is for, the owner included; 1 is a personal one, as every plan stored before this. Copied onto the purchase and the membership like every other term.</summary>
    public int Seats { get; private set; } = 1;

    /// <summary>DEC-451 — whether the owner of a shared membership may add a child who has no account.</summary>
    public bool AllowsChildren { get; private set; }

    /// <summary>The Individual bit of <see cref="Scope"/> — what the flag this replaced (#7409) meant.</summary>
    public bool CoversIndividualSessions => Scope.HasFlag(PlanScope.Individual);

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core for materialization.
    private MembershipPlan() { }

    private MembershipPlan(
        MembershipPlanId id,
        TenantId tenantId,
        string name,
        int visitCount,
        bool isUnlimited,
        int validityDays,
        long priceKopecks,
        PlanScope scope)
    {
        Id = id;
        TenantId = tenantId;
        Name = name;
        VisitCount = visitCount;
        IsUnlimited = isUnlimited;
        ValidityDays = validityDays;
        PriceKopecks = priceKopecks;
        Scope = scope;
        IsActive = true;
    }

    public static MembershipPlan Create(
        TenantId tenantId,
        string name,
        int visitCount,
        bool isUnlimited,
        int validityDays,
        long priceKopecks,
        PlanScope scope = PlanScopes.Default,
        int? pauseDaysAllowed = null,
        int? firstVisitStartWithinDays = null,
        int? giftValidMonths = null,
        string? termsText = null,
        int seats = 1,
        bool allowsChildren = false)
    {
        EnsureSharing(seats, allowsChildren);
        EnsureSellable(name, visitCount, isUnlimited, validityDays, priceKopecks);
        EnsurePause(pauseDaysAllowed);
        EnsureFirstVisitStart(firstVisitStartWithinDays);
        EnsureGiftValidMonths(giftValidMonths);
        var terms = NormalizeTerms(termsText);

        var plan = new MembershipPlan(
            MembershipPlanId.New(), tenantId, name.Trim(), isUnlimited ? 0 : visitCount,
            isUnlimited, validityDays, priceKopecks, PlanScopes.Ensure(scope));
        plan.PauseDaysAllowed = pauseDaysAllowed;
        plan.FirstVisitStartWithinDays = firstVisitStartWithinDays;
        plan.GiftValidMonths = giftValidMonths;
        plan.TermsText = terms;
        plan.Seats = seats;
        plan.AllowsChildren = allowsChildren;
        plan._events.Add(new MembershipPlanCreated(
            tenantId, plan.Id, plan.Name, plan.VisitCount, plan.IsUnlimited,
            plan.ValidityDays, plan.PriceKopecks, DateTimeOffset.UtcNow, plan.CoversIndividualSessions, plan.Scope,
            plan.PauseDaysAllowed, plan.FirstVisitStartWithinDays, plan.GiftValidMonths));
        return plan;
    }

    /// <summary>
    /// Edits the plan's sellable terms. Judges each field the SAME way <see cref="Create"/> does, but only a
    /// field that is being CHANGED (D21-K5), so a plan stored before the bounds is not locked by a price edit.
    ///
    /// <para>Editing a plan does NOT touch memberships already issued from it. Those carry their own
    /// visits and window, copied at issue time; a plan is a template, not a live parent. Re-pricing next
    /// month's offer must not silently re-price what someone already bought.</para>
    /// </summary>
    public void UpdateDetails(
        string name, int visitCount, bool isUnlimited, int validityDays, long priceKopecks,
        PlanScope scope)
    {
        // D21-K5: only a field being CHANGED is judged. A plan stored before the 1–100 / 1–365 bounds keeps its 200 visits or
        // 400 days, and editing its price must not re-validate them.
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name.Trim() != Name)
            EnsureName(name);
        if (isUnlimited != IsUnlimited || (!isUnlimited && visitCount != VisitCount))
            EnsureVisits(visitCount, isUnlimited);
        if (validityDays != ValidityDays)
            EnsureDuration(validityDays);
        if (priceKopecks != PriceKopecks)
            EnsurePrice(priceKopecks);

        Name = name.Trim();
        IsUnlimited = isUnlimited;
        VisitCount = isUnlimited ? 0 : visitCount;
        ValidityDays = validityDays;
        PriceKopecks = priceKopecks;
        Scope = PlanScopes.Ensure(scope);

        _events.Add(new MembershipPlanUpdated(
            TenantId, Id, Name, VisitCount, IsUnlimited, ValidityDays, PriceKopecks, DateTimeOffset.UtcNow,
            CoversIndividualSessions, Scope, PauseDaysAllowed, FirstVisitStartWithinDays, GiftValidMonths));
    }

    /// <summary>
    /// DEC-418 (#10847) — sets or clears the pause allowance. Its own method, not a parameter of <see cref="UpdateDetails"/>: an
    /// edit form that does not know the field yet must not wipe a configured allowance by passing nothing. Like every term, it
    /// changes what the NEXT buyer gets and never what someone already holds.
    /// </summary>
    public void SetPauseAllowance(int? days, DateTimeOffset now)
    {
        EnsurePause(days);
        if (days == PauseDaysAllowed)
            return;

        PauseDaysAllowed = days;
        _events.Add(new MembershipPlanUpdated(
            TenantId, Id, Name, VisitCount, IsUnlimited, ValidityDays, PriceKopecks, now,
            CoversIndividualSessions, Scope, PauseDaysAllowed, FirstVisitStartWithinDays, GiftValidMonths));
    }

    /// <summary>DEC-419 (#10848) — sets or clears the first-visit start. Its own method for the reason <see cref="SetPauseAllowance"/> is.</summary>
    public void SetFirstVisitStart(int? withinDays, DateTimeOffset now)
    {
        EnsureFirstVisitStart(withinDays);
        if (withinDays == FirstVisitStartWithinDays)
            return;

        FirstVisitStartWithinDays = withinDays;
        _events.Add(new MembershipPlanUpdated(
            TenantId, Id, Name, VisitCount, IsUnlimited, ValidityDays, PriceKopecks, now,
            CoversIndividualSessions, Scope, PauseDaysAllowed, FirstVisitStartWithinDays, GiftValidMonths));
    }

    /// <summary>D52-X39 (#11551) — puts the plan on or off gift sale. Its own method for the reason <see cref="SetPauseAllowance"/> is. It changes what the NEXT buyer can do; a gift already bought keeps its own date.</summary>
    public void SetGiftOffer(int? validMonths, DateTimeOffset now)
    {
        EnsureGiftValidMonths(validMonths);
        if (validMonths == GiftValidMonths)
            return;

        GiftValidMonths = validMonths;
        _events.Add(new MembershipPlanUpdated(
            TenantId, Id, Name, VisitCount, IsUnlimited, ValidityDays, PriceKopecks, now,
            CoversIndividualSessions, Scope, PauseDaysAllowed, FirstVisitStartWithinDays, GiftValidMonths));
    }

    /// <summary>
    /// #10850 — sets, replaces or clears the plan's «Умови користування» text. Its own method, not a parameter of
    /// <see cref="UpdateDetails"/>, for the reason <see cref="SetPauseAllowance"/> is. Blank clears it. Changes what the NEXT buyer reads;
    /// a purchase already requested keeps the text it copied.
    /// </summary>
    public void SetTermsText(string? text, DateTimeOffset now)
    {
        var terms = NormalizeTerms(text);
        if (terms == TermsText)
            return;

        TermsText = terms;
        _events.Add(new MembershipPlanUpdated(
            TenantId, Id, Name, VisitCount, IsUnlimited, ValidityDays, PriceKopecks, now,
            CoversIndividualSessions, Scope, PauseDaysAllowed, FirstVisitStartWithinDays, GiftValidMonths));
    }

    /// <summary>DEC-451 — sets whether the plan is for one person or several. Its own method for the reason <see cref="SetPauseAllowance"/> is.</summary>
    public void SetSharing(int seats, bool allowsChildren, DateTimeOffset now)
    {
        EnsureSharing(seats, allowsChildren);
        if (seats == Seats && allowsChildren == AllowsChildren)
            return;

        Seats = seats;
        AllowsChildren = allowsChildren;
        _events.Add(new MembershipPlanUpdated(
            TenantId, Id, Name, VisitCount, IsUnlimited, ValidityDays, PriceKopecks, now,
            CoversIndividualSessions, Scope, PauseDaysAllowed, FirstVisitStartWithinDays, GiftValidMonths));
    }

    private static void EnsureSharing(int seats, bool allowsChildren)
    {
        if (seats < 1 || seats > Membership.MaxSeats || (allowsChildren && seats == 1))
            throw new InvalidOperationException("membership.seats_invalid");
    }

    // Plain text: trimmed, a blank value is «no text», at most TermsTextMaxLength characters, no control characters other than a line break or a tab.
    // Markup is not interpreted anywhere — the page writes the text as text — so nothing is stripped here that a person typed.
    internal static string? NormalizeTerms(string? text)
    {
        var trimmed = text?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return null;
        if (trimmed.Length > TermsTextMaxLength || trimmed.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')))
            throw new InvalidOperationException("membership.plan_terms_invalid");
        return trimmed;
    }

    internal static void EnsureGiftValidMonths(int? validMonths)
    {
        if (validMonths is < 1 or > MembershipGift.MaxValidMonths)
            throw new InvalidOperationException("membership.plan_gift_months_invalid");
    }

    private static void EnsureFirstVisitStart(int? withinDays)
    {
        if (withinDays is < 1 or > FirstVisitStartDaysMax)
            throw new InvalidOperationException("membership.plan_first_visit_start_invalid");
    }

    private static void EnsurePause(int? days)
    {
        if (days is < 0 or > PauseDaysMax)
            throw new InvalidOperationException("membership.plan_pause_invalid");
    }

    /// <summary>
    /// The plan's full invariant set, shared by <see cref="Create"/> and <see cref="UpdateDetails"/> so
    /// the two paths cannot drift apart — the failure <see cref="Membership"/> avoids by repeating the
    /// same three checks in both of its own, and which a shared guard makes structural instead of
    /// remembered.
    /// </summary>
    internal static void EnsureSellable(string name, int visitCount, bool isUnlimited, int validityDays, long priceKopecks)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        EnsureName(name);
        EnsureVisits(visitCount, isUnlimited);
        EnsureDuration(validityDays);
        EnsurePrice(priceKopecks);
    }

    // The name column is varchar(128), and this is the surface where a human FREE-TYPES it. Without this guard an over-long name
    // passes every domain check and fails in Npgsql as `22001 value too long` at SaveChanges — an infrastructure exception surfacing
    // through the application layer, which the admin form cannot map to a field. Checked against the TRIMMED value, because that is
    // what gets stored.
    private static void EnsureName(string name)
    {
        if (name.Trim().Length > NameMaxLength)
            throw new InvalidOperationException("membership.plan_name_invalid");
    }

    // Unlimited plans ignore the visit count; count-based ones need one to VisitCountMax (D21-M2). Same shape as Membership.Create, a
    // distinct error code — a plan is rejected at catalog-authoring time, and a caller that cannot tell which of the two refused it
    // cannot say where to send the operator.
    private static void EnsureVisits(int visitCount, bool isUnlimited)
    {
        if (!isUnlimited && visitCount is <= 0 or > VisitCountMax)
            throw new InvalidOperationException("membership.plan_visits_invalid");
    }

    // A plan must describe a window Membership.Create accepts. That aggregate allows validUntil == validFrom (a same-day pass, #3066),
    // which is ValidityDays == 1 here — so one day is the floor, and zero is not "no expiry" but an unrepresentable window.
    private static void EnsureDuration(int validityDays)
    {
        if (validityDays is <= 0 or > ValidityDaysMax)
            throw new InvalidOperationException("membership.plan_duration_invalid");
    }

    // Mirrors Shop's shop.product_price_invalid. A free plan is not a sellable catalog entry: the purchase chain this feeds
    // (#3733/#3736/#3737) drives a payment, and an amount of zero has no checkout to complete, so it would strand the buyer.
    private static void EnsurePrice(long priceKopecks)
    {
        if (priceKopecks is <= 0 or > PriceKopecksMax)
            throw new InvalidOperationException("membership.plan_price_invalid");
    }

    /// <summary>
    /// Withdraws the plan from sale. Idempotent.
    ///
    /// <para><b>Deliberately does not cascade.</b> Memberships already issued from this plan stay valid
    /// and usable — structurally, because a <see cref="Membership"/> holds no reference back to its plan
    /// and copies its terms at issue time. Withdrawing an offer is a catalog decision; revoking what
    /// someone paid for is not, and must never be reachable by the same click.</para>
    /// </summary>
    public void Deactivate()
    {
        if (!IsActive)
            return;

        IsActive = false;
        _events.Add(new MembershipPlanDeactivated(TenantId, Id, DateTimeOffset.UtcNow));
    }

    /// <summary>Returns the plan to sale. Idempotent.</summary>
    public void Activate()
    {
        if (IsActive)
            return;

        IsActive = true;
        _events.Add(new MembershipPlanActivated(TenantId, Id, DateTimeOffset.UtcNow));
    }

    /// <summary>
    /// The validity window a membership issued from this plan on <paramref name="firstDay"/> must carry.
    ///
    /// <para><b>This exists so the off-by-one is computed ONCE.</b> <see cref="ValidityDays"/> counts
    /// INCLUSIVELY: a 1-day plan is valid for its first day only, so the window ends on
    /// <c>firstDay + (ValidityDays - 1)</c>, not <c>firstDay + ValidityDays</c>. Every consumer in the
    /// purchase chain (#3733, #3736, #3737) needs this arithmetic, and the naive form is off by a day in
    /// the direction that gives away a day the studio did not sell — or, for a plan of 1, describes a
    /// two-day pass.</para>
    ///
    /// <para>Both ends are collapsed to midnight UTC, which is what <see cref="Membership.Create"/> does to
    /// whatever it is handed (#3075). Done here as well so the value this returns is the value that gets
    /// stored, rather than one that merely survives normalisation — the same reasoning as #3075's "check
    /// what you store": a caller comparing this window against a stored one must not find them different.
    /// This module treats a membership boundary as a DATE, never an instant (#3066), which is why the
    /// argument is the first DAY and not a purchase timestamp.</para>
    /// </summary>
    public (DateTimeOffset ValidFrom, DateTimeOffset ValidUntil) ValidityWindowFrom(DateOnly firstDay) =>
        MembershipValidity.WindowFrom(firstDay, ValidityDays);

    /// <summary>
    /// The visit balance a membership issued from this plan starts with — 0 for an unlimited plan, matching
    /// how <see cref="Membership.Create"/> holds <see cref="Membership.RemainingVisits"/> for one.
    /// </summary>
    public int InitialVisits => IsUnlimited ? 0 : VisitCount;
}
