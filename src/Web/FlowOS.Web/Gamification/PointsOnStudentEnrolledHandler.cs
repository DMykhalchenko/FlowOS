// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Application.Rewards;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Modules.LearningPaths.Domain.Events;

namespace FlowOS.Web.Gamification;

// #6533 — LearningPaths must not reference Gamification directly (IPointsAwardPort's own doc: "never by
// referencing the Gamification context directly"). Lives in the web host, the only layer that may
// reference both modules — mirrors GamificationTriggerService's booking-side trigger, but reacts to the
// outbox event rather than being called inline from an endpoint, since StudentEnrolled is already
// drained universally by DomainEventOutboxInterceptor (ADR-0015).
//
// #6571, DEC-154 item 5 — what the enrolment earns is decided by the plan owner's rules (IRewardRuleSource), not by a constant
// here, and it is earned by every subject: a studio's CRM client (a tenant) and a platform actor on a teacher's plan (none).
// «Points stay on studio plans» (DEC-146 rule 5) was the rule DEC-154 lifted.
public sealed class PointsOnStudentEnrolledHandler : IOutboxEventHandler
{
    private readonly AwardForLearningPlanHandler _award;

    public PointsOnStudentEnrolledHandler(AwardForLearningPlanHandler award) => _award = award;

    public string EventType => typeof(StudentEnrolled).FullName!;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = LearningPlanOutboxPayload.Read(message, "outbox.student_enrolled_unreadable");

        // #5246 — correlation key is the enrollment's own id, never a bare "enrolled" label: a fixed
        // label collides with every other award of that subject (Gamification's uniqueness is
        // per (tenant, subject, source), not per event instance).
        return _award.HandleAsync(
            new AwardForLearningPlanCommand(
                payload.Tenant, payload.Owner, payload.GamificationSubject, RewardTrigger.Enrolled,
                LearningPlanSources.Enrolled(payload.EnrollmentId.Value), "enrolled"),
            cancellationToken);
    }
}
