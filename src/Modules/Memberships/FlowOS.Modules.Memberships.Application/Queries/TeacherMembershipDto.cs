// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

public sealed record TeacherMembershipPlanDto(
    Guid Id, string Name, int VisitCount, bool IsUnlimited, int ValidityDays, long PriceKopecks, bool IsActive, PlanScope Scope)
{
    public static TeacherMembershipPlanDto From(TeacherMembershipPlan p) =>
        new(p.Id.Value, p.Name, p.VisitCount, p.IsUnlimited, p.ValidityDays, p.PriceKopecks, p.IsActive, p.Scope);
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
