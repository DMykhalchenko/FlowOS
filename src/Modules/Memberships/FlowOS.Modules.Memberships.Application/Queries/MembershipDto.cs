// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Domain.Aggregates;

namespace FlowOS.Modules.Memberships.Application.Queries;

public sealed record MembershipDto(
    Guid Id,
    Guid ClientId,
    string PlanName,
    int RemainingVisits,
    string Status,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidUntil,
    // #5608 — RemainingVisits is 0 by construction for an unlimited membership (Membership.cs), not
    // "no visits left"; a caller displaying RemainingVisits as a visit count needs this to tell the two
    // apart. Defaulted so every existing positional construction of this DTO stays valid.
    bool IsUnlimited = false,
    // #6770 — copied from the plan at issue time; false for a membership issued without one.
    bool CoversIndividualSessions = false)
{
    public static MembershipDto From(Membership m) => new(
        m.Id.Value, m.ClientId.Value, m.PlanName,
        m.RemainingVisits, m.Status.ToString(),
        m.ValidFrom, m.ValidUntil, m.IsUnlimited, m.CoversIndividualSessions);
}
