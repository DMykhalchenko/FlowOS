// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Gamification.Domain.Aggregates;

namespace FlowOS.Modules.Gamification.Application.Queries;

public sealed record RewardDto(Guid Id, string Name, int PointCost, bool IsActive)
{
    public static RewardDto From(Reward r) => new(r.Id.Value, r.Name, r.PointCost, r.IsActive);
}
