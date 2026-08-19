// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

public readonly record struct FollowEdgeId(Guid Value)
{
    public static FollowEdgeId New() => new(Guid.NewGuid());
    public static FollowEdgeId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
