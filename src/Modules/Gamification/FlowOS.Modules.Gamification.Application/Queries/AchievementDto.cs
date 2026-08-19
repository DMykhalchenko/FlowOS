// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Gamification.Domain.Aggregates;

namespace FlowOS.Modules.Gamification.Application.Queries;

public sealed record AchievementDto(Guid Id, Guid ClientId, string Type, bool IsUnlocked, DateTimeOffset? UnlockedAt)
{
    public static AchievementDto From(Achievement a) =>
        new(a.Id.Value, a.ClientId.Value, a.Type.ToString(), a.IsUnlocked, a.UnlockedAt);
}
