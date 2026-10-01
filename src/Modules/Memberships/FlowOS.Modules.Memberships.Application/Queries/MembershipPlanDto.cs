// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Domain.Aggregates;

namespace FlowOS.Modules.Memberships.Application.Queries;

public sealed record MembershipPlanDto(
    Guid Id,
    string Name,
    int VisitCount,
    bool IsUnlimited,
    int ValidityDays,
    long PriceKopecks,
    bool IsActive,
    bool CoversIndividualSessions = false)
{
    public static MembershipPlanDto From(MembershipPlan p) => new(
        p.Id.Value, p.Name, p.VisitCount, p.IsUnlimited,
        p.ValidityDays, p.PriceKopecks, p.IsActive, p.CoversIndividualSessions);
}
