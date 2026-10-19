// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Domain.Events;

public sealed record AchievementUnlocked(
    TenantId? TenantId,
    AchievementId AchievementId,
    GamificationSubject Subject,
    AchievementType Type,
    string TriggerRef,
    DateTimeOffset OccurredAt)
    : ICarriesPersonalData
{
    // DEC-154 / DEC-137 — a Client subject is CRM's export responsibility (a studio's own client record); a
    // PlatformActor subject (a teacher plan's student) has no CRM record anywhere and would otherwise be
    // invisible to that person's own export. The same split StudentEnrolled makes.
    public void Describe(IPersonalDataWriter writer)
    {
        if (Subject.Kind != GamificationSubjectKind.PlatformActor)
            return;
        writer.About(PersonalDataSubject.Actor(new PlatformActorId(Subject.Id)), "gamification.achievement")
              .Field("achievement_id", AchievementId.Value.ToString())
              .Field("type", Type.ToString())
              .Field("unlocked_at", OccurredAt);
    }
}
