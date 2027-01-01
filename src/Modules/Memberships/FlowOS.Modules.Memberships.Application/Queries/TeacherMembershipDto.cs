// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

public sealed record TeacherMembershipPlanDto(
    Guid Id, string Name, int VisitCount, bool IsUnlimited, int ValidityDays, long PriceKopecks, bool IsActive, PlanScope Scope, int? GiftValidMonths = null)
{
    public static TeacherMembershipPlanDto From(TeacherMembershipPlan p) =>
        new(p.Id.Value, p.Name, p.VisitCount, p.IsUnlimited, p.ValidityDays, p.PriceKopecks, p.IsActive, p.Scope, p.GiftValidMonths);
}

public sealed record TeacherMembershipDto(
    Guid Id,
    Guid StudentId,
    string PlanName,
    int RemainingVisits,
    bool IsUnlimited,
    string Status,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidUntil,
    PlanScope Scope)
{
    public static TeacherMembershipDto From(TeacherMembership m) =>
        new(m.Id.Value, m.StudentId.Value, m.PlanName, m.RemainingVisits, m.IsUnlimited, m.Status.ToString(),
            m.ValidFrom, m.ValidUntil, m.Scope);
}

// #12666 — a teacher's sale as «Оплати» and the student card show it: what was sold, to whom, for how much, and whether the money is in.
public sealed record TeacherMembershipSaleDto(
    Guid Id,
    Guid StudentId,
    string PlanName,
    int VisitCount,
    bool IsUnlimited,
    int ValidityDays,
    long PriceKopecks,
    DateOnly FirstDay,
    TeacherMembershipSaleStatus Status,
    TeacherSalePaymentMethod? PaidWith,
    DateTimeOffset SoldAt,
    Guid? MembershipId)
{
    public static TeacherMembershipSaleDto From(TeacherMembershipSale s) =>
        new(s.Id.Value, s.StudentId.Value, s.PlanName, s.VisitCount, s.IsUnlimited, s.ValidityDays, s.PriceKopecks, s.FirstDay, s.Status, s.PaidWith,
            s.SoldAt, s.MembershipId?.Value);
}

// #12603 — a gift order as its buyer reads it.
public sealed record TeacherGiftOrderDto(
    Guid Id,
    Guid TeacherId,
    Guid PlanId,
    int VisitCount,
    bool IsUnlimited,
    string PlanName,
    long PriceKopecks,
    int ValidMonths,
    string RecipientName,
    string? Wish,
    TeacherGiftOrderStatus Status,
    DateTimeOffset OrderedAt,
    DateTimeOffset ConfirmBy,
    Guid BuyerId = default,
    int ValidityDays = 0,
    // The buyer's own read of a confirmed order (layer 4c): the live gift's code and last day. Never filled for the teacher.
    string? GiftCode = null,
    DateTimeOffset? GiftValidUntil = null)
{
    public static TeacherGiftOrderDto From(TeacherGiftOrder o) =>
        new(o.Id.Value, o.ActorId.Value, o.PlanId.Value, o.VisitCount, o.IsUnlimited, o.PlanName, o.PriceKopecks, o.ValidMonths,
            o.RecipientName, o.Wish, o.Status, o.OrderedAt, o.ConfirmBy, o.Buyer.Value, o.ValidityDays);

    // A record writes out every member, and the code must not reach a log.
    public override string ToString() => $"{nameof(TeacherGiftOrderDto)} {Id} {Status}";
}
