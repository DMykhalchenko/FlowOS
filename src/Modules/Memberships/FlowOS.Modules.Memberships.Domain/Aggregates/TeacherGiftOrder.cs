// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Aggregates;

// #12603 (D52-X88) — a teacher's plan ordered as a gift and waiting for the money, which the buyer hands to the teacher directly. No Order and no Payment (both are
// tenant-required, DEC-107). The order keeps the plan's terms and price as they were, so a later edit of the plan changes nothing already ordered. No code exists here:
// the TeacherMembershipGift is issued only when the teacher confirms the money.
public sealed class TeacherGiftOrder : IPlatformOwned, IHasDomainEvents
{
    /// <summary>How long the teacher has to confirm the money before the order is cancelled (D52-X88).</summary>
    public const int ConfirmationDays = 7;

    private readonly List<object> _events = [];

    // Required by EF Core for materialization.
    private TeacherGiftOrder() { }

    public TeacherGiftOrderId Id { get; private set; }

    /// <summary>The seller: the teacher whose plan this is.</summary>
    public PlatformActorId ActorId { get; private set; }

    public PlatformActorId Buyer { get; private set; }

    public MembershipPlanId PlanId { get; private set; }

    public string PlanName { get; private set; } = string.Empty;

    public int VisitCount { get; private set; }

    public bool IsUnlimited { get; private set; }

    public int ValidityDays { get; private set; }

    public PlanScope Scope { get; private set; }

    public long PriceKopecks { get; private set; }

    /// <summary>The plan's «Подарунок дійсний, місяців» when it was ordered; counted from the day the money is confirmed.</summary>
    public int ValidMonths { get; private set; }

    public string RecipientName { get; private set; } = string.Empty;

    public string? Wish { get; private set; }

    public TeacherGiftOrderStatus Status { get; private set; }

    public DateTimeOffset OrderedAt { get; private set; }

    public DateTimeOffset ConfirmBy => OrderedAt.AddDays(ConfirmationDays);

    public TeacherSalePaymentMethod? PaidWith { get; private set; }

    /// <summary>When the order stopped waiting: confirmed, cancelled or lapsed.</summary>
    public DateTimeOffset? ClosedAt { get; private set; }

    public TeacherMembershipGiftId? GiftId { get; private set; }

    /// <summary>Waiting and past its seven days: it can no longer be confirmed, only lapsed.</summary>
    public bool IsDue(DateTimeOffset now) => Status == TeacherGiftOrderStatus.AwaitingPayment && now >= ConfirmBy;

    // The teacher took the money: the gift and its code are made now, on the terms copied at order. The order's id is the gift's purchase, so one order gives one gift.
    public TeacherMembershipGift ConfirmPayment(TeacherSalePaymentMethod method, GiftCode code, DateTimeOffset now, TimeZoneInfo sellerZone)
    {
        EnsureAwaiting();
        if (IsDue(now))
            throw new InvalidOperationException("membership.gift_order_not_awaiting_payment");

        var gift = TeacherMembershipGift.Issue(
            ActorId, PlanId, PlanName, Id.Value, Buyer, RecipientName, Wish, ValidMonths, code, now, sellerZone, confirmedBy: ActorId);
        Status = TeacherGiftOrderStatus.Confirmed;
        PaidWith = method;
        ClosedAt = now;
        GiftId = gift.Id;
        return gift;
    }

    // The recipient activates the gift (D52-X88, D52-X92): an ordinary teacher membership on the terms that were paid for, its term counted from the activation day.
    public TeacherMembership CreateMembership(PlatformActorId recipient, DateOnly activationDay, DateTimeOffset now)
    {
        if (Status != TeacherGiftOrderStatus.Confirmed)
            throw new InvalidOperationException("membership.gift_order_not_confirmed");
        if (recipient == ActorId)
            throw new InvalidOperationException("membership.sale_to_self");

        var (validFrom, validUntil) = MembershipValidity.WindowFrom(activationDay, ValidityDays);
        return TeacherMembership.Issue(ActorId, recipient, PlanName, VisitCount, IsUnlimited, validFrom, validUntil, Scope, now);
    }

    // The teacher withdraws an order nobody paid; no code was made, so nothing is revoked.
    public void Cancel(DateTimeOffset now)
    {
        EnsureAwaiting();
        Close(TeacherGiftOrderStatus.Cancelled, now);
    }

    // Seven days passed with no confirmation (D52-X88). The buyer is told once, from the event.
    public void Lapse(DateTimeOffset now)
    {
        EnsureAwaiting();
        if (!IsDue(now))
            throw new InvalidOperationException("membership.gift_order_not_due");

        Close(TeacherGiftOrderStatus.Lapsed, now);
    }

    private void EnsureAwaiting()
    {
        if (Status != TeacherGiftOrderStatus.AwaitingPayment)
            throw new InvalidOperationException("membership.gift_order_not_awaiting_payment");
    }

    private void Close(TeacherGiftOrderStatus status, DateTimeOffset now)
    {
        Status = status;
        ClosedAt = now;
        _events.Add(new TeacherGiftOrderClosed(ActorId, Buyer, Id, status == TeacherGiftOrderStatus.Lapsed, now));
    }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    internal static TeacherGiftOrder Place(TeacherMembershipPlan plan, PlatformActorId buyer, string? recipientName, string? wish, DateTimeOffset now, TeacherGiftOrderId? id)
    {
        if (buyer == plan.ActorId)
            throw new InvalidOperationException("membership.sale_to_self");

        var (recipient, wishText) = MembershipGift.EnsureWords(recipientName, wish);

        var order = new TeacherGiftOrder
        {
            Id = id ?? TeacherGiftOrderId.New(),
            ActorId = plan.ActorId,
            Buyer = buyer,
            PlanId = plan.Id,
            PlanName = plan.Name,
            VisitCount = plan.VisitCount,
            IsUnlimited = plan.IsUnlimited,
            ValidityDays = plan.ValidityDays,
            Scope = plan.Scope,
            PriceKopecks = plan.PriceKopecks,
            ValidMonths = plan.GiftValidMonths!.Value,
            RecipientName = recipient,
            Wish = wishText,
            Status = TeacherGiftOrderStatus.AwaitingPayment,
            OrderedAt = now,
        };
        order._events.Add(new TeacherGiftOrdered(order.ActorId, buyer, order.Id, order.PlanId, order.PriceKopecks, now));
        return order;
    }

    /// <summary>
    /// #12603 (DEC-431) — a deleted account's words leave the order once it waits for nothing. Answers false, and changes nothing, for an order still waiting for its money; idempotent. For a confirmed
    /// order the caller checks that its gift is settled: the order cannot know.
    /// </summary>
    public bool EraseWordsOnceClosed()
    {
        if (Status == TeacherGiftOrderStatus.AwaitingPayment)
            return false;

        RecipientName = MembershipGift.ErasedRecipientName;
        Wish = null;
        return true;
    }

    // The account merge (DEC-137 §4): the retired actor's rows follow the survivor.
    public void MoveActorOnMerge(PlatformActorId retired, PlatformActorId survivor)
    {
        if (ActorId == retired)
            ActorId = survivor;

        if (Buyer == retired)
            Buyer = survivor;
    }
}
