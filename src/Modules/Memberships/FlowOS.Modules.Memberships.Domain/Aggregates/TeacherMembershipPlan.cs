// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Aggregates;

// DEC-417 (#9266) — the package a TEACHER sells in their own name. A teacher with no space has no tenant (DEC-011), so this is
// not a MembershipPlan: that one is a studio's data and stays ITenantOwned. A separate aggregate owned by the teacher's
// PlatformActorId makes the DEC-276 G1 boundary structural — no query over studio plans can reach it and no query over this
// one can reach a studio's — instead of an owner column every reader must remember to filter on. The sellable terms are
// judged by the same guard as a studio's plan.
public sealed class TeacherMembershipPlan : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];

    public MembershipPlanId Id { get; private set; }

    public PlatformActorId ActorId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public int VisitCount { get; private set; }

    public bool IsUnlimited { get; private set; }

    public int ValidityDays { get; private set; }

    public long PriceKopecks { get; private set; }

    public bool IsActive { get; private set; }

    public PlanScope Scope { get; private set; }

    /// <inheritdoc cref="MembershipPlan.GiftValidMonths"/>
    public int? GiftValidMonths { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    // #11580 — the account merge: the teacher's plans follow the person to the surviving account (DEC-137 §4). A row of another actor is left as it is.
    public void MoveActorOnMerge(PlatformActorId retired, PlatformActorId survivor)
    {
        if (ActorId == retired)
            ActorId = survivor;
    }

    // Required by EF Core for materialization.
    private TeacherMembershipPlan() { }

    public static TeacherMembershipPlan Create(
        PlatformActorId teacherId,
        string name,
        int visitCount,
        bool isUnlimited,
        int validityDays,
        long priceKopecks,
        DateTimeOffset now,
        PlanScope scope = PlanScopes.Default,
        int? giftValidMonths = null)
    {
        MembershipPlan.EnsureSellable(name, visitCount, isUnlimited, validityDays, priceKopecks);
        MembershipPlan.EnsureGiftValidMonths(giftValidMonths);

        var plan = new TeacherMembershipPlan
        {
            Id = MembershipPlanId.New(),
            ActorId = teacherId,
            Name = name.Trim(),
            VisitCount = isUnlimited ? 0 : visitCount,
            IsUnlimited = isUnlimited,
            ValidityDays = validityDays,
            PriceKopecks = priceKopecks,
            Scope = PlanScopes.Ensure(scope),
            IsActive = true,
            GiftValidMonths = giftValidMonths,
        };
        plan._events.Add(new TeacherMembershipPlanCreated(
            teacherId, plan.Id, plan.Name, plan.VisitCount, plan.IsUnlimited, plan.ValidityDays,
            plan.PriceKopecks, plan.Scope, now, plan.GiftValidMonths));
        return plan;
    }

    // #12666 — the teacher edits their plan from «Мої абонементи» (board TeacherPackages → PlanNew). Like MembershipPlan.UpdateDetails it changes what the NEXT
    // buyer gets and never what a student already holds; the whole sellable shape is judged again, since a teacher plan was born under the current bounds.
    public void UpdateDetails(string name, int visitCount, bool isUnlimited, int validityDays, long priceKopecks, PlanScope scope, DateTimeOffset now)
    {
        MembershipPlan.EnsureSellable(name, visitCount, isUnlimited, validityDays, priceKopecks);

        Name = name.Trim();
        IsUnlimited = isUnlimited;
        VisitCount = isUnlimited ? 0 : visitCount;
        ValidityDays = validityDays;
        PriceKopecks = priceKopecks;
        Scope = PlanScopes.Ensure(scope);
        _events.Add(new TeacherMembershipPlanUpdated(ActorId, Id, Name, VisitCount, IsUnlimited, ValidityDays, PriceKopecks, Scope, now, GiftValidMonths));
    }

    /// <inheritdoc cref="MembershipPlan.SetGiftOffer"/>
    public void SetGiftOffer(int? validMonths, DateTimeOffset now)
    {
        MembershipPlan.EnsureGiftValidMonths(validMonths);
        if (validMonths == GiftValidMonths)
            return;

        GiftValidMonths = validMonths;
        _events.Add(new TeacherMembershipPlanUpdated(ActorId, Id, Name, VisitCount, IsUnlimited, ValidityDays, PriceKopecks, Scope, now, GiftValidMonths));
    }

    // Withdrawing an offer never touches what a student already holds: a TeacherMembership copies its terms at sale and
    // keeps no reference back, exactly as Membership does.
    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;

    // #12666 — «Продати абонемент» starts a sale awaiting payment; the abonement is issued when the teacher accepts the money (TeacherMembershipSale.AcceptPayment).
    public TeacherMembershipSale StartSale(PlatformActorId studentId, DateOnly firstDay, DateTimeOffset now)
    {
        if (!IsActive)
            throw new InvalidOperationException("membership.plan_not_offered");

        return TeacherMembershipSale.Start(this, studentId, firstDay, now);
    }

    // #12603 (D52-X88) — a person orders this plan as a gift; the code comes only when the teacher confirms the money.
    public TeacherGiftOrder OrderGift(PlatformActorId buyer, string? recipientName, string? wish, DateTimeOffset now, TeacherGiftOrderId? id = null)
    {
        if (!IsActive)
            throw new InvalidOperationException("membership.plan_not_offered");
        if (GiftValidMonths is null)
            throw new InvalidOperationException("membership.plan_not_giftable");

        return TeacherGiftOrder.Place(this, buyer, recipientName, wish, now, id);
    }

    // Sells the plan to a student: the membership carries the plan's visits and window, never its price (payment-patterns.md
    // §Entitlement Mapping — the amount stays on the Payments record of the purchase).
    public TeacherMembership Sell(PlatformActorId studentId, DateOnly firstDay, DateTimeOffset now)
    {
        if (!IsActive)
            throw new InvalidOperationException("membership.plan_not_offered");

        var (validFrom, validUntil) = MembershipValidity.WindowFrom(firstDay, ValidityDays);
        return TeacherMembership.Issue(ActorId, studentId, Name, VisitCount, IsUnlimited, validFrom, validUntil, Scope, now);
    }
}
