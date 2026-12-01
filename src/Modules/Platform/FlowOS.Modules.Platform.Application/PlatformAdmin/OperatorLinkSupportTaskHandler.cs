// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Modules.Platform.Application.PlatformAdmin;

public sealed record OperatorLinkSupportTaskCommand(OperatorContext Operator, Guid ConversationId, int? Number, string? Reason);

/// <summary>
/// «Завести задачу» on a support thread (D52-X41, the mechanism of a feedback's linked issue, #6969): the number of the issue made from the thread is kept on it, or
/// cleared. Like every operator change it carries a reason and an audit entry written first.
/// </summary>
public sealed class OperatorLinkSupportTaskHandler
{
    private readonly OperatorAuditTrail _audit;
    private readonly IOperatorAuditRepository _auditStore;
    private readonly IOperatorSupportThreads _threads;

    public OperatorLinkSupportTaskHandler(OperatorAuditTrail audit, IOperatorAuditRepository auditStore, IOperatorSupportThreads threads)
    {
        _audit = audit;
        _auditStore = auditStore;
        _threads = threads;
    }

    public async Task HandleAsync(OperatorLinkSupportTaskCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Reason) || command.Reason.Trim().Length < Tenant.MinReasonLength)
            throw new InvalidOperationException(DomainErrorCodes.Tenant.ReasonRequired);

        _audit.StageChange(
            command.Operator, OperatorAuditActions.SupportLinkTask, OperatorAuditSubjectKind.SupportThread, command.ConversationId, null, command.Reason.Trim());
        await _auditStore.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await _threads.LinkTaskAsync(command.ConversationId, command.Number, cancellationToken).ConfigureAwait(false);
    }
}
