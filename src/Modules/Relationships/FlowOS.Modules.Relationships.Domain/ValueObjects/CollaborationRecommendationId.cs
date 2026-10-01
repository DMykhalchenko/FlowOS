// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

public readonly record struct CollaborationRecommendationId(Guid Value)
{
    public static CollaborationRecommendationId New() => new(Guid.NewGuid());
    public static CollaborationRecommendationId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
