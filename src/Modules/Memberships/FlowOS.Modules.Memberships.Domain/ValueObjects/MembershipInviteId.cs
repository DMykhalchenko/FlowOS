// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Memberships.Domain.ValueObjects;

public readonly record struct MembershipInviteId(Guid Value)
{
    public static MembershipInviteId New() => new(Guid.NewGuid());
}
