// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Memberships.Domain.ValueObjects;

public readonly record struct MembershipPlanId(Guid Value)
{
    public static MembershipPlanId New() => new(Guid.NewGuid());
}
