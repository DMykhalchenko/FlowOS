// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

public readonly record struct TeacherSeekRequestId(Guid Value)
{
    public static TeacherSeekRequestId New() => new(Guid.NewGuid());
    public static TeacherSeekRequestId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
