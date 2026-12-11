// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Memberships.Domain.ValueObjects;

public readonly record struct TeacherMembershipSaleId(Guid Value)
{
    public static TeacherMembershipSaleId New() => new(Guid.NewGuid());
}
