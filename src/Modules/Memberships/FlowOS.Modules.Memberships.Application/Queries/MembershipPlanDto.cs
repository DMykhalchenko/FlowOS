// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

public sealed record MembershipPlanDto(
    Guid Id,
    string Name,
    int VisitCount,
    bool IsUnlimited,
    int ValidityDays,
    long PriceKopecks,
    bool IsActive,
    PlanScope Scope = PlanScopes.Default,
    int? PauseDaysAllowed = null,
    int? FirstVisitStartWithinDays = null,
    int? GiftValidMonths = null,
    string? TermsText = null,
    int Seats = 1,
    bool AllowsChildren = false)
{
    public bool CoversIndividualSessions => Scope.HasFlag(PlanScope.Individual);

    public static MembershipPlanDto From(MembershipPlan p) => new(
        p.Id.Value, p.Name, p.VisitCount, p.IsUnlimited,
        p.ValidityDays, p.PriceKopecks, p.IsActive, p.Scope, p.PauseDaysAllowed, p.FirstVisitStartWithinDays, p.GiftValidMonths, p.TermsText, p.Seats, p.AllowsChildren);
}
