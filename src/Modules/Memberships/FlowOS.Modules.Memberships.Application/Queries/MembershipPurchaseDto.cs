// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Domain.Aggregates;

namespace FlowOS.Modules.Memberships.Application.Queries;

public sealed record MembershipPurchaseDto(
    Guid Id,
    string Status,
    string PlanName,
    int VisitCount,
    bool IsUnlimited,
    int ValidityDays,
    long PriceKopecks,
    Guid? MembershipId,
    int? FirstVisitStartWithinDays = null,
    MembershipPurchaseGiftDto? Gift = null,
    DateTimeOffset RequestedAt = default)
{
    public static MembershipPurchaseDto From(MembershipPurchase p) => new(
        p.Id.Value, p.Status.ToString(), p.PlanName, p.VisitCount, p.IsUnlimited,
        p.ValidityDays, p.PriceKopecks, p.MembershipId?.Value, p.FirstVisitStartWithinDays,
        MembershipPurchaseGiftDto.From(p), p.RequestedAt);
}
