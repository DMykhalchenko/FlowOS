// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.Collaborations;

public readonly record struct CollaborationId(Guid Value)
{
    public static CollaborationId New() => new(Guid.NewGuid());
    public static CollaborationId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
