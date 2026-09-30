// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

public readonly record struct TeacherStudentInvitationId(Guid Value)
{
    public static TeacherStudentInvitationId New() => new(Guid.NewGuid());
    public static TeacherStudentInvitationId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
