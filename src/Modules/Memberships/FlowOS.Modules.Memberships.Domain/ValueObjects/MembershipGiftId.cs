// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Memberships.Domain.ValueObjects;

public readonly record struct MembershipGiftId(Guid Value)
{
    public static MembershipGiftId New() => new(Guid.NewGuid());
}
