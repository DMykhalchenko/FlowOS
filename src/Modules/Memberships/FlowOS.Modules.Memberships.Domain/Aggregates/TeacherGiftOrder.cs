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

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    internal static TeacherGiftOrder Place(TeacherMembershipPlan plan, PlatformActorId buyer, string? recipientName, string? wish, DateTimeOffset now)
    {
        if (buyer == plan.ActorId)
            throw new InvalidOperationException("membership.sale_to_self");

        var (recipient, wishText) = MembershipGift.EnsureWords(recipientName, wish);

        var order = new TeacherGiftOrder
        {
            Id = TeacherGiftOrderId.New(),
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

    // The account merge (DEC-137 §4): the retired actor's rows follow the survivor.
    public void MoveActorOnMerge(PlatformActorId retired, PlatformActorId survivor)
    {
        if (ActorId == retired)
            ActorId = survivor;

        if (Buyer == retired)
            Buyer = survivor;
    }
}
