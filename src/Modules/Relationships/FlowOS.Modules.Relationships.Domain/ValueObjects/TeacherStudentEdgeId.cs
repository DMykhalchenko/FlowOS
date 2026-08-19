// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

public readonly record struct TeacherStudentEdgeId(Guid Value)
{
    public static TeacherStudentEdgeId New() => new(Guid.NewGuid());
    public static TeacherStudentEdgeId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
