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
    DateTimeOffset ValidUntil)
{
    public static MembershipDto From(Membership m) => new(
        m.Id.Value, m.ClientId.Value, m.PlanName,
        m.RemainingVisits, m.Status.ToString(),
        m.ValidFrom, m.ValidUntil);
}
