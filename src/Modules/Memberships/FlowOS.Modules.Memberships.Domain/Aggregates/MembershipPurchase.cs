// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Aggregates;

/// <summary>
/// #3733 — one client's attempt to buy one plan, from request through completion or cancellation.
///
/// <para><b>A separate aggregate, not an extension of <see cref="Membership"/></b> (owner ruling on #3642,
/// 2026-08-06). <see cref="Membership"/> is untouched by this feature: no new status, no state-machine
/// change. A purchase that never completes must leave NO membership behind — modelling the attempt as an
/// unpaid membership would put a not-yet-paid-for entitlement into the same table the booking path reads,
/// where one forgotten predicate lets someone book on it.</para>
///
/// <para><b>On success a NEW membership is created through the ordinary <c>Membership.Create</c>
/// factory</b> — identical to a staff-created one — and its id is recorded here. Nothing about an
/// online-bought membership differs afterwards, which is the point: the rest of the product must not learn
/// that purchases exist.</para>
/// </summary>
public sealed class MembershipPurchase : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];

    public MembershipPurchaseId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public MembershipClientId ClientId { get; private set; }
    public MembershipPlanId PlanId { get; private set; }

    // ── The snapshot ─────────────────────────────────────────────────────
    //
    // The plan's terms AS THEY WERE WHEN THE PURCHASE WAS REQUESTED, frozen. They are never re-read from
    // the live plan afterwards, and that is the whole reason they are copied here rather than joined:
    // MembershipPlan.UpdateDetails can re-price a plan and Deactivate can withdraw it at any moment,
    // including between a client pressing "buy" and their payment landing. Reading the live plan at
    // completion would charge one price and grant another's terms, silently, with the evidence overwritten.

    public string PlanName { get; private set; } = string.Empty;
    public int VisitCount { get; private set; }
    public bool IsUnlimited { get; private set; }
    public int ValidityDays { get; private set; }
    public long PriceKopecks { get; private set; }

    /// <inheritdoc cref="MembershipPlan.CoversIndividualSessions"/>
    public PlanScope Scope { get; private set; }

    // DEC-418 (#10847) — the plan's pause allowance, snapshotted at request time like every other term.
    public int? PauseDaysAllowed { get; private set; }

    // DEC-419 (#10848) — the plan's first-visit start, snapshotted at request time.
    public int? FirstVisitStartWithinDays { get; private set; }

    /// <summary>#10850 — the plan's «Умови користування» as the buyer saw them, snapshotted at request time: a later edit of the plan never changes what was agreed.</summary>
    public string? TermsText { get; private set; }

    /// <summary>DEC-451 — snapshot of <see cref="MembershipPlan.Seats"/> and <see cref="MembershipPlan.AllowsChildren"/>.</summary>
    public int Seats { get; private set; } = 1;

    public bool AllowsChildren { get; private set; }

    /// <inheritdoc cref="MembershipPlan.CoversIndividualSessions"/>
    public bool CoversIndividualSessions => Scope.HasFlag(PlanScope.Individual);

    public MembershipPurchaseStatus Status { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public string? CancellationReason { get; private set; }

    /// <summary>The membership created on completion. Null until then, and never set on a cancelled purchase.</summary>
    public MembershipId? MembershipId { get; private set; }

    // ── A gift (D52-X39, DEC-426) ────────────────────────────────────────
    //
    // All null for an ordinary purchase. A gift purchase pays for a membership for ANOTHER person: it never produces a membership for the buyer, it produces a MembershipGift (see IssueGift).

    /// <summary>The private person who pays; <see cref="ClientId"/> is their record in the space, as for any purchase.</summary>
    public PlatformActorId? GiftBuyer { get; private set; }

    public string? GiftRecipientName { get; private set; }

    public string? GiftWish { get; private set; }

    /// <summary>The plan's «Подарунок дійсний, місяців» when the gift was bought, snapshotted like every other term.</summary>
    public int? GiftValidMonths { get; private set; }

    /// <summary>The gift issued on completion. Null until then, and always null for an ordinary purchase.</summary>
    public MembershipGiftId? GiftId { get; private set; }

    public bool IsGift => GiftBuyer is not null;

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    // #11580 — the account merge: the buyer of a gift purchase moves to the surviving account (DEC-137 §4).
    public void MoveGiftBuyerOnMerge(PlatformActorId retired, PlatformActorId survivor)
    {
        if (GiftBuyer == retired)
            GiftBuyer = survivor;
    }

    // #12080 (owner, 04.12) — the gift's words go with a deleted account once the gift is settled (MembershipGift.EraseWordsOnceSettled), or once the purchase is cancelled. The name becomes the same neutral
    // word the gift takes, never null: a null name is what marks an ordinary purchase in the readers of a buyer's gifts. The amount and the terms stay.
    public void EraseGiftWords()
    {
        if (!IsGift)
            return;

        GiftRecipientName = MembershipGift.ErasedRecipientName;
        GiftWish = null;
    }

    // #12748 — where the buyer came from: the first touch and the last non-direct one, as a booking keeps them. Both null for a direct visitor.
    public AttributionInfo? Attribution { get; private set; }
    public AttributionInfo? LastTouch { get; private set; }

    // Recorded once, when the purchase is requested.
    public void RecordTouches(AttributionInfo? first, AttributionInfo? last)
    {
        if (Attribution is not null || LastTouch is not null)
            throw new InvalidOperationException("membership.purchase_touches_already_recorded");

        Attribution = first;
        LastTouch = last;
    }

    // Required by EF Core for materialization.
    private MembershipPurchase() { }

    // #7486 / DEC-277 item 5 — an unfinished or finished purchase of the retired client follows the person to the survivor: the grant on
    // settlement reads this ClientId, and left on the tombstone it would issue the membership to a client that no longer exists.
    public void MoveToClient(MembershipClientId survivorClientId) => ClientId = survivorClientId;

    /// <summary>
    /// Opens a purchase against a plan, snapshotting its terms. Takes the <see cref="MembershipPlan"/>
    /// itself rather than loose values so the snapshot cannot disagree with the plan it names — a caller
    /// assembling the fields by hand is a caller that can transpose two of them.
    /// </summary>
    public static MembershipPurchase Request(MembershipPlan plan, MembershipClientId clientId, DateTimeOffset now)
    {
        // An inactive plan is not on sale. Checked here rather than trusted from the caller because this is
        // the only door into a purchase, and the storefront's "is it listed" query is a different question
        // asked at a different time — a plan can be withdrawn between the page rendering and the click.
        if (!plan.IsActive)
            throw new InvalidOperationException("membership.plan_not_available");

        var purchase = new MembershipPurchase
        {
            Id = MembershipPurchaseId.New(),
            TenantId = plan.TenantId,
            ClientId = clientId,
            PlanId = plan.Id,
            PlanName = plan.Name,
            VisitCount = plan.VisitCount,
            IsUnlimited = plan.IsUnlimited,
            ValidityDays = plan.ValidityDays,
            PriceKopecks = plan.PriceKopecks,
            Scope = plan.Scope,
            PauseDaysAllowed = plan.PauseDaysAllowed,
            FirstVisitStartWithinDays = plan.FirstVisitStartWithinDays,
            TermsText = plan.TermsText,
            Seats = plan.Seats,
            AllowsChildren = plan.AllowsChildren,
            Status = MembershipPurchaseStatus.Requested,
            RequestedAt = now,
        };

        purchase._events.Add(new MembershipPurchaseRequested(
            purchase.TenantId, purchase.Id, clientId, plan.Id, purchase.PlanName, purchase.VisitCount,
            purchase.IsUnlimited, purchase.ValidityDays, purchase.PriceKopecks, now, purchase.CoversIndividualSessions, purchase.Scope));
        return purchase;
    }

    /// <summary>
    /// Opens a purchase of a plan as a gift for another person. Everything the gift will need is judged and snapshotted here, before any money moves: the settlement that issues it must not be able to refuse.
    /// </summary>
    public static MembershipPurchase RequestGift(MembershipPlan plan, MembershipClientId buyerClientId, PlatformActorId buyer, string? recipientName, string? wish, DateTimeOffset now)
    {
        if (plan.GiftValidMonths is not { } validMonths)
            throw new InvalidOperationException("membership.plan_not_giftable");

        var (recipient, wishText) = MembershipGift.EnsureWords(recipientName, wish);

        var purchase = Request(plan, buyerClientId, now);
        purchase.GiftBuyer = buyer;
        purchase.GiftRecipientName = recipient;
        purchase.GiftWish = wishText;
        purchase.GiftValidMonths = validMonths;
        return purchase;
    }

    /// <summary>
    /// The money for a gift purchase landed: the gift is issued from the snapshot, valid from <paramref name="paidAt"/>, and the purchase is complete. No membership and no purchase event — the gift announces
    /// itself (<c>MembershipGiftIssued</c>). The caller stores the returned gift and this purchase in one unit of work.
    /// </summary>
    public MembershipGift IssueGift(GiftCode code, DateTimeOffset paidAt, TimeZoneInfo sellerZone, DateTimeOffset now, PlatformActorId? confirmedBy = null)
    {
        if (GiftBuyer is not { } buyer || GiftValidMonths is not { } validMonths)
            throw new InvalidOperationException("membership.purchase_not_a_gift");

        if (Status == MembershipPurchaseStatus.Completed)
            throw new InvalidOperationException("membership.purchase_already_completed");

        if (Status == MembershipPurchaseStatus.Cancelled)
            throw new InvalidOperationException("membership.purchase_cancelled");

        var gift = MembershipGift.Issue(TenantId, PlanId.Value, PlanName, Id.Value, buyer, GiftRecipientName, GiftWish, validMonths, code, paidAt, sellerZone, confirmedBy);
        Status = MembershipPurchaseStatus.Completed;
        GiftId = gift.Id;
        CompletedAt = now;
        return gift;
    }

    /// <summary>
    /// Records that the purchase succeeded and which membership it produced.
    ///
    /// <para><b>Idempotent by necessity, not by courtesy.</b> The outbox delivers at least once
    /// (ADR-0015), so #3737's handler WILL see the same payment-completed event twice, and the second
    /// delivery must not create a second membership or a second event. A repeat carrying the SAME
    /// membership id is a no-op.</para>
    ///
    /// <para>A repeat carrying a DIFFERENT membership id is refused rather than ignored. That is not a
    /// redelivery — it means two memberships were created for one payment, and the client is one
    /// entitlement richer than they paid for. Swallowing it as "idempotent" would make the duplicate
    /// permanent and unobservable; the whole point of the guard is to be told.</para>
    /// </summary>
    public void Complete(MembershipId membershipId, DateTimeOffset now)
    {
        // A gift is paid for by someone who is not getting the membership.
        if (IsGift)
            throw new InvalidOperationException("membership.purchase_is_gift");

        if (Status == MembershipPurchaseStatus.Completed)
        {
            if (MembershipId != membershipId)
                throw new InvalidOperationException("membership.purchase_already_completed");

            return;
        }

        if (Status == MembershipPurchaseStatus.Cancelled)
            throw new InvalidOperationException("membership.purchase_cancelled");

        Status = MembershipPurchaseStatus.Completed;
        MembershipId = membershipId;
        CompletedAt = now;
        _events.Add(new MembershipPurchaseCompleted(TenantId, Id, ClientId, membershipId, now));
    }

    /// <summary>
    /// Abandons the purchase — payment failed, expired, or the client walked away. Terminal.
    ///
    /// <para>Idempotent on repeat for the same reason <see cref="Complete"/> is. A COMPLETED purchase is
    /// refused: the client has already been given the membership, so "cancel" here would leave the
    /// entitlement in place while the record claims it was never bought. Undoing a completed purchase is a
    /// refund — a different operation, in Payments, with money in it.</para>
    /// </summary>
    public void Cancel(string reasonCode, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);

        if (Status == MembershipPurchaseStatus.Cancelled)
            return;

        if (Status == MembershipPurchaseStatus.Completed)
            throw new InvalidOperationException("membership.purchase_already_completed");

        Status = MembershipPurchaseStatus.Cancelled;
        CancelledAt = now;
        CancellationReason = reasonCode;
        _events.Add(new MembershipPurchaseCancelled(TenantId, Id, ClientId, reasonCode, now));
    }

    /// <summary>
    /// D52-X17a (#11261, layer 3) — «Зарахувати» of a late payment for this purchase: the lapse of a refused charge cancelled it (`membership_purchase.payment_failed`), the money came anyway and the host kept it, so it is
    /// open again and the credit event grants the membership as any settlement does. ONLY a purchase the failed payment cancelled is reopened — one cancelled any other way stays cancelled
    /// (membership.purchase_not_cancelled_by_failed_payment), and a Completed one already holds its membership (nothing to do). Raises no event: the purchase was never announced as paid.
    /// </summary>
    public void ReinstateAfterLateSettlement()
    {
        if (Status != MembershipPurchaseStatus.Cancelled)
            return;

        if (CancellationReason != "membership_purchase.payment_failed")
            throw new InvalidOperationException("membership.purchase_not_cancelled_by_failed_payment");

        Status = MembershipPurchaseStatus.Requested;
        CancelledAt = null;
        CancellationReason = null;
    }

    /// <summary>
    /// The validity window the membership issued from this purchase must carry, computed from the SNAPSHOT
    /// rather than the live plan. Shares its arithmetic with <see cref="MembershipPlan.ValidityWindowFrom"/>
    /// (see <see cref="MembershipValidity"/>) so the two cannot answer differently for the same terms.
    /// </summary>
    public (DateTimeOffset ValidFrom, DateTimeOffset ValidUntil) ValidityWindowFrom(DateOnly firstDay) =>
        MembershipValidity.WindowFrom(firstDay, ValidityDays);

    /// <summary>
    /// DEC-419 (#10848) — the window a membership issued on <paramref name="purchaseDay"/> carries and, for a first-visit plan,
    /// the latest day its term may start. A first-visit membership is issued with the WIDEST window it could end with (the term
    /// counted from the last possible start day), so it is usable from the purchase day; the first consumed visit then pulls the
    /// end in (<see cref="Membership.TryConsumeVisit"/>). With no visit by the latest day, the stored window already is the
    /// final one — no job has to fix it.
    /// </summary>
    public (DateTimeOffset ValidFrom, DateTimeOffset ValidUntil, DateOnly? StartLatestOn) TermWindowFrom(DateOnly purchaseDay)
    {
        var (validFrom, validUntil) = ValidityWindowFrom(purchaseDay);
        return FirstVisitStartWithinDays is { } within
            ? (validFrom, validUntil.AddDays(within), purchaseDay.AddDays(within))
            : (validFrom, validUntil, null);
    }

    /// <inheritdoc cref="MembershipPlan.InitialVisits"/>
    public int InitialVisits => IsUnlimited ? 0 : VisitCount;

    /// <summary>
    /// The ordinary <see cref="Membership"/> these snapshot terms make for <paramref name="clientId"/>, its term counted from <paramref name="firstDay"/> (a studio calendar day). One mapping for the two ways a
    /// purchase turns into a membership: the payer's own on settlement, and a gift's recipient on activation (<paramref name="acquiredAt"/> is the payment's instant there, the activation's here).
    /// </summary>
    public Membership CreateMembership(MembershipClientId clientId, DateOnly firstDay, DateTimeOffset acquiredAt)
    {
        var (validFrom, validUntil, termStartLatestOn) = TermWindowFrom(firstDay);
        return Membership.Create(
            TenantId,
            clientId,
            PlanName,
            InitialVisits,
            validFrom,
            validUntil,
            IsUnlimited,
            // #3744 — the acquisition MOMENT breaks the tie when two of a client's memberships expire on the same day.
            purchasedAt: acquiredAt,
            scope: Scope,
            pauseDaysAllowed: PauseDaysAllowed,
            termStartLatestOn: termStartLatestOn,
            sourcePlanId: PlanId.Value,
            seats: Seats,
            allowsChildren: AllowsChildren);
    }
}
