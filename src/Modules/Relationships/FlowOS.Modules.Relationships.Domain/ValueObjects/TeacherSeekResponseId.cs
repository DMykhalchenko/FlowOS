// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

public readonly record struct TeacherSeekResponseId(Guid Value)
{
    public static TeacherSeekResponseId New() => new(Guid.NewGuid());
    public static TeacherSeekResponseId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
