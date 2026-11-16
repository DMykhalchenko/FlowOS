// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;

namespace FlowOS.Modules.Platform.Application.Outbox;

// #5987 — same shape as SubscriptionOperatorActionHandler (#5985/DEC-140): the audit entry is staged
// and committed in the SAME SaveChangesAsync as the change (ADR-0022), never a separate save.
public sealed class RequeueOutboxMessageHandler
{
    private readonly IOutboxAdminRepository _outbox;
    private readonly OperatorAuditTrail _audit;

    public RequeueOutboxMessageHandler(IOutboxAdminRepository outbox, OperatorAuditTrail audit)
    {
        _outbox = outbox;
        _audit = audit;
    }

    public async Task RequeueAsync(RequeueOutboxMessageCommand command, CancellationToken cancellationToken)
    {
        // Before anything is staged: a requeue without a reason is not half-done, it is not started (DEC-306).
        if (string.IsNullOrWhiteSpace(command.Reason))
            throw new InvalidOperationException("platform.outbox.reason_required");

        var outcome = await _outbox.TryStageRequeueAsync(command.MessageId, cancellationToken).ConfigureAwait(false);

        switch (outcome)
        {
            case OutboxRequeueOutcome.NotFound:
                throw new InvalidOperationException("platform.outbox.not_found");
            case OutboxRequeueOutcome.NotStuck:
                throw new InvalidOperationException("platform.outbox.not_stuck");
            case OutboxRequeueOutcome.UnsafeSubscriber:
                throw new InvalidOperationException("platform.outbox.requeue_unsafe_subscriber");
            case OutboxRequeueOutcome.Staged:
                _audit.StageChange(
                    command.Operator, OperatorAuditActions.OutboxRequeue, OperatorAuditSubjectKind.OutboxMessage,
                    command.MessageId, subjectStudioId: null, command.Reason.Trim());
                await _outbox.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(outcome), outcome, null);
        }
    }
}
