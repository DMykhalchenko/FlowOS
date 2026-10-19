// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Gamification.Domain.Aggregates;

namespace FlowOS.Modules.Gamification.Application.Queries;

// RewardId is null for a badge an owner's rule gave (#7397): that grant names its rule (RuleId) and carries the badge, and it can be
// revoked (RevokedAt) when the plan that earned it is withdrawn from.
public sealed record RewardGrantDto(
    Guid Id, Guid ClientId, Guid? RewardId, int PointsSpent, DateTimeOffset GrantedAt,
    Guid? RuleId = null, string? BadgeName = null, string? BadgeIconKey = null, DateTimeOffset? RevokedAt = null)
{
    public static RewardGrantDto From(RewardGrant g) =>
        new(g.Id.Value, g.Subject.Id, g.RewardId?.Value, g.PointsSpent, g.GrantedAt,
            g.RuleId?.Value, g.BadgeName, g.BadgeIconKey, g.RevokedAt);
}
