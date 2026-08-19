// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Domain.Events;

public sealed record PointsAwarded(
    TenantId TenantId,
    PointTransactionId TransactionId,
    AchievementClientId ClientId,
    int Points,
    string Source,
    DateTimeOffset OccurredAt);
