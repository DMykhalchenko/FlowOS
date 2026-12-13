// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Memberships.Domain.ValueObjects;

public readonly record struct TeacherMembershipGiftId(Guid Value)
{
    public static TeacherMembershipGiftId New() => new(Guid.NewGuid());
}
