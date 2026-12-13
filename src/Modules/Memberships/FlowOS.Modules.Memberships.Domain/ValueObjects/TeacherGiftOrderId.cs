// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Memberships.Domain.ValueObjects;

public readonly record struct TeacherGiftOrderId(Guid Value)
{
    public static TeacherGiftOrderId New() => new(Guid.CreateVersion7());
}
