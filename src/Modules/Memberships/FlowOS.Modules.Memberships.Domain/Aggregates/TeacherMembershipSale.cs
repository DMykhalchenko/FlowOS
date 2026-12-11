// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Aggregates;

// #12666 (DEC-417; owner 11.12, option c) — a teacher with no space sold one of their abonements and waits for the money. There is no Order and no Payment
// (both are tenant-required, DEC-107): the teacher accepts the payment in person, and only then is the TeacherMembership issued (owner 18.11: issued AFTER
// payment). The sale keeps a snapshot of the plan's terms and price, so a later edit of the plan changes nothing already sold.
public sealed class TeacherMembershipSale : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];

    public TeacherMembershipSaleId Id { get; private set; }

    public PlatformActorId ActorId { get; private set; }

    public PlatformActorId StudentId { get; private set; }

    public MembershipPlanId PlanId { get; private set; }

    public string PlanName { get; private set; } = string.Empty;

    public int VisitCount { get; private set; }

    public bool IsUnlimited { get; private set; }

    public int ValidityDays { get; private set; }

    public PlanScope Scope { get; private set; }

    public long PriceKopecks { get; private set; }

    public DateOnly FirstDay { get; private set; }

    public TeacherMembershipSaleStatus Status { get; private set; }

    public TeacherSalePaymentMethod? PaidWith { get; private set; }

    public DateTimeOffset SoldAt { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public MembershipId? MembershipId { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core for materialization.
    private TeacherMembershipSale() { }

    internal static TeacherMembershipSale Start(TeacherMembershipPlan plan, PlatformActorId studentId, DateOnly firstDay, DateTimeOffset now)
    {
        if (studentId == plan.ActorId)
            throw new InvalidOperationException("membership.sale_to_self");

        var sale = new TeacherMembershipSale
        {
            Id = TeacherMembershipSaleId.New(),
            ActorId = plan.ActorId,
            StudentId = studentId,
            PlanId = plan.Id,
            PlanName = plan.Name,
            VisitCount = plan.VisitCount,
            IsUnlimited = plan.IsUnlimited,
            ValidityDays = plan.ValidityDays,
            Scope = plan.Scope,
            PriceKopecks = plan.PriceKopecks,
            FirstDay = firstDay,
            Status = TeacherMembershipSaleStatus.AwaitingPayment,
            SoldAt = now,
        };
        sale._events.Add(new TeacherMembershipSaleStarted(sale.ActorId, sale.StudentId, sale.Id, sale.PlanId, sale.PriceKopecks, now));
        return sale;
    }

    // The teacher took the money: the abonement is issued now, on the terms copied at sale. A second press is refused, so one sale gives one abonement.
    public TeacherMembership AcceptPayment(TeacherSalePaymentMethod method, DateTimeOffset now)
    {
        if (Status != TeacherMembershipSaleStatus.AwaitingPayment)
            throw new InvalidOperationException("membership.sale_not_awaiting_payment");

        var (validFrom, validUntil) = MembershipValidity.WindowFrom(FirstDay, ValidityDays);
        var membership = TeacherMembership.Issue(ActorId, StudentId, PlanName, VisitCount, IsUnlimited, validFrom, validUntil, Scope, now);
        Status = TeacherMembershipSaleStatus.Paid;
        PaidWith = method;
        ClosedAt = now;
        MembershipId = membership.Id;
        _events.Add(new TeacherMembershipSalePaid(ActorId, StudentId, Id, membership.Id, PriceKopecks, method, now));
        return membership;
    }

    // The teacher withdraws a sale nobody paid; nothing was issued, so nothing is revoked.
    public void Cancel(DateTimeOffset now)
    {
        if (Status != TeacherMembershipSaleStatus.AwaitingPayment)
            throw new InvalidOperationException("membership.sale_not_awaiting_payment");

        Status = TeacherMembershipSaleStatus.Cancelled;
        ClosedAt = now;
        _events.Add(new TeacherMembershipSaleCancelled(ActorId, StudentId, Id, now));
    }

    // The account merge (DEC-137 §4), as TeacherMembership does it: the retired actor's rows follow the survivor.
    public void MoveActorOnMerge(PlatformActorId retired, PlatformActorId survivor)
    {
        if (ActorId == retired)
            ActorId = survivor;

        if (StudentId == retired)
            StudentId = survivor;
    }
}
