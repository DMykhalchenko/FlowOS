// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Domain.Events;

public sealed record PointsAwarded(
    TenantId? TenantId,
    PointTransactionId TransactionId,
    GamificationSubject Subject,
    int Points,
    string Source,
    DateTimeOffset OccurredAt)
    : ICarriesPersonalData
{
    // See AchievementUnlocked.Describe: only a platform actor's own points are reported here.
    public void Describe(IPersonalDataWriter writer)
    {
        if (Subject.Kind != GamificationSubjectKind.PlatformActor)
            return;
        writer.About(PersonalDataSubject.Actor(new PlatformActorId(Subject.Id)), "gamification.points")
              .Field("transaction_id", TransactionId.Value.ToString())
              .Field("points", Points.ToString(CultureInfo.InvariantCulture))
              .Field("source", Source)
              .Field("awarded_at", OccurredAt);
    }
}
