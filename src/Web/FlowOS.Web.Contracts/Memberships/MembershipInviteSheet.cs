// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Web.Memberships;

/// <summary>DEC-451 — what the holder of an invitation link is shown: the plan and what is left of it, never another member.</summary>
public sealed record MembershipInviteSheet(
    MembershipInviteState State,
    string OwnerName = "",
    string SpaceName = "",
    string PlanName = "",
    int Remaining = 0,
    int Total = 0,
    bool IsUnlimited = false,
    PlanScope Scope = PlanScopes.Default,
    DateTimeOffset ValidUntil = default)
{
    public static MembershipInviteSheet Unknown { get; } = new(MembershipInviteState.Unknown);

    public static MembershipInviteSheet TooMany { get; } = new(MembershipInviteState.TooMany);
}
