// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Domain.Events;

public sealed record AchievementUnlocked(
    TenantId TenantId,
    AchievementId AchievementId,
    AchievementClientId ClientId,
    AchievementType Type,
    string TriggerRef,
    DateTimeOffset OccurredAt);
