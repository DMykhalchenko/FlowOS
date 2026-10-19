// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Application.Rewards;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Modules.LearningPaths.Domain.Events;

namespace FlowOS.Web.Gamification;

// #6533 — see PointsOnStudentEnrolledHandler's own note: this and PointsOnEnrollmentCompletedHandler are
// its siblings for the other two LearningPaths outbox events that used to flow through the deleted
// GamificationPointsAdapter/IPointsPort indirection in LearningPaths.Infrastructure. #6571 — the same rules-and-every-subject
// rule applies.
public sealed class PointsOnStepCompletedHandler : IOutboxEventHandler
{
    private readonly AwardForLearningPlanHandler _award;

    public PointsOnStepCompletedHandler(AwardForLearningPlanHandler award) => _award = award;

    public string EventType => typeof(StepCompleted).FullName!;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = LearningPlanOutboxPayload.Read(message, "outbox.step_completed_unreadable");
        var stepId = payload.StepId?.Value ?? throw new InvalidOperationException("outbox.step_completed_unreadable");

        // The key names the step, so a step completed by the automatic «Зараховано» and a class attended (keyed by its
        // occurrence) are two facts and never one award twice.
        return _award.HandleAsync(
            new AwardForLearningPlanCommand(
                payload.Tenant, payload.Owner, payload.GamificationSubject, RewardTrigger.StepCompleted,
                LearningPlanSources.Step(payload.EnrollmentId.Value, stepId), "step_completed"),
            cancellationToken);
    }
}
