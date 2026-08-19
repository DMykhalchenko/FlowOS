// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Domain.Aggregates;

namespace FlowOS.Modules.Memberships.Application.Queries;

// The editable projection of a single membership (#1414): the admin-editable field set the create
// form carries, used to pre-fill the edit page. Unlike MembershipDto it exposes IsUnlimited (the «Тип»
// toggle). Tenant-scoped — resolved via GetMembershipForEditQuery.
public sealed record MembershipEditDto(
    Guid Id,
    string PlanName,
    int RemainingVisits,
    bool IsUnlimited,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidUntil,
    string Status)
{
    public static MembershipEditDto From(Membership m) => new(
        m.Id.Value,
        m.PlanName,
        m.RemainingVisits,
        m.IsUnlimited,
        m.ValidFrom,
        m.ValidUntil,
        m.Status.ToString());
}
