// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

public readonly record struct TeacherClientActId(Guid Value)
{
    public static TeacherClientActId New() => new(Guid.NewGuid());
    public static TeacherClientActId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
