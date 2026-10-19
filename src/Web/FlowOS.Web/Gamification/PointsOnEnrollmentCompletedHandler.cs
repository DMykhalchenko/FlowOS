// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Application.Rewards;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Modules.LearningPaths.Domain.Events;

namespace FlowOS.Web.Gamification;

// #6533 — see PointsOnStudentEnrolledHandler's own note. #6571 — the same rules-and-every-subject rule applies.
public sealed class PointsOnEnrollmentCompletedHandler : IOutboxEventHandler
{
    private readonly AwardForLearningPlanHandler _award;

    public PointsOnEnrollmentCompletedHandler(AwardForLearningPlanHandler award) => _award = award;

    public string EventType => typeof(EnrollmentCompleted).FullName!;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = LearningPlanOutboxPayload.Read(message, "outbox.enrollment_completed_unreadable");

        return _award.HandleAsync(
            new AwardForLearningPlanCommand(
                payload.Tenant, payload.Owner, payload.GamificationSubject, RewardTrigger.PlanCompleted,
                LearningPlanSources.PlanCompleted(payload.EnrollmentId.Value), "path_completed"),
            cancellationToken);
    }
}
