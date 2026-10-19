// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.LearningPaths.Domain.Events;

namespace FlowOS.Web.Gamification;

// #6571, DEC-154 item 5 — the fourth LearningPaths consumer: a student who withdraws gives back what the enrollment earned. The
// ledger is append-only (docs/domain/gamification.md), so each award the enrollment raised gets one linked negative entry; a
// redelivered message finds them already there and changes nothing. A consumer that throws poisons the message for its
// co-subscribers, so a withdrawal with nothing to reverse is a quiet no-op.
public sealed class PointsReversedOnEnrollmentWithdrawnHandler : IOutboxEventHandler
{
    private readonly ReverseLearningPlanAwardsHandler _reverse;

    public PointsReversedOnEnrollmentWithdrawnHandler(ReverseLearningPlanAwardsHandler reverse) => _reverse = reverse;

    public string EventType => typeof(EnrollmentWithdrawn).FullName!;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = LearningPlanOutboxPayload.Read(message, "outbox.enrollment_withdrawn_unreadable");

        return _reverse.HandleAsync(
            new ReverseLearningPlanAwardsCommand(payload.Tenant, payload.GamificationSubject, payload.EnrollmentId.Value),
            cancellationToken);
    }
}
