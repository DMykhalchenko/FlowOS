// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Gamification.Domain.Aggregates;

namespace FlowOS.Modules.Gamification.Application.Queries;

public sealed record RewardGrantDto(Guid Id, Guid ClientId, Guid RewardId, int PointsSpent, DateTimeOffset GrantedAt)
{
    public static RewardGrantDto From(RewardGrant g) =>
        new(g.Id.Value, g.ClientId.Value, g.RewardId.Value, g.PointsSpent, g.GrantedAt);
}
