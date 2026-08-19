// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Domain.Events;

public sealed record RewardGranted(
    TenantId TenantId,
    RewardGrantId GrantId,
    AchievementClientId ClientId,
    RewardId RewardId,
    int PointsSpent,
    DateTimeOffset OccurredAt);
