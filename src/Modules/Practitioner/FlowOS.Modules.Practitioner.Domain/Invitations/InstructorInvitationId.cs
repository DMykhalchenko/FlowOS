// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.Invitations;

public readonly record struct InstructorInvitationId(Guid Value)
{
    public static InstructorInvitationId New() => new(Guid.NewGuid());
    public static InstructorInvitationId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
