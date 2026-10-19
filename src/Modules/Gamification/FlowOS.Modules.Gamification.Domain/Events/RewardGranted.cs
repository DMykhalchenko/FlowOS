// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Domain.Events;

public sealed record RewardGranted(
    TenantId? TenantId,
    RewardGrantId GrantId,
    GamificationSubject Subject,
    RewardId RewardId,
    int PointsSpent,
    DateTimeOffset OccurredAt)
    : ICarriesPersonalData
{
    // See AchievementUnlocked.Describe: only a platform actor's own rewards are reported here.
    public void Describe(IPersonalDataWriter writer)
    {
        if (Subject.Kind != GamificationSubjectKind.PlatformActor)
            return;
        writer.About(PersonalDataSubject.Actor(new PlatformActorId(Subject.Id)), "gamification.reward_grant")
              .Field("grant_id", GrantId.Value.ToString())
              .Field("reward_id", RewardId.Value.ToString())
              .Field("points_spent", PointsSpent.ToString(CultureInfo.InvariantCulture))
              .Field("granted_at", OccurredAt);
    }
}
