// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

public readonly record struct TeacherClientProfileId(Guid Value)
{
    public static TeacherClientProfileId New() => new(Guid.NewGuid());
    public static TeacherClientProfileId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
