// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Modules.Platform.Application.PlatformAdmin;

public sealed record ReplyToSupportThreadCommand(OperatorContext Operator, Guid ConversationId, string? Text, string? Reason);

/// <summary>
/// An operator answers in a support thread (D52-X41, DEC-425 item 4): a REASON for EVERY message, the audit entry written BEFORE the message goes — an audit that
/// fails, fails the write closed (ADR-0022) — and the reason is the Audit's, never in the message. The thread is the entry's subject.
/// </summary>
public sealed class ReplyToSupportThreadHandler
{
    private readonly OperatorAuditTrail _audit;
    private readonly IOperatorAuditRepository _auditStore;
    private readonly IOperatorSupportThreads _threads;

    public ReplyToSupportThreadHandler(OperatorAuditTrail audit, IOperatorAuditRepository auditStore, IOperatorSupportThreads threads)
    {
        _audit = audit;
        _auditStore = auditStore;
        _threads = threads;
    }

    public async Task HandleAsync(ReplyToSupportThreadCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Reason) || command.Reason.Trim().Length < Tenant.MinReasonLength)
            throw new InvalidOperationException(DomainErrorCodes.Tenant.ReasonRequired);
        if (string.IsNullOrWhiteSpace(command.Text))
            throw new InvalidOperationException(DomainErrorCodes.Conversations.MessageEmpty);

        _audit.StageChange(
            command.Operator, OperatorAuditActions.SupportReply, OperatorAuditSubjectKind.SupportThread, command.ConversationId, null, command.Reason.Trim());
        await _auditStore.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await _threads.ReplyAsync(command.Operator.Actor, command.ConversationId, command.Text, cancellationToken).ConfigureAwait(false);
    }
}
