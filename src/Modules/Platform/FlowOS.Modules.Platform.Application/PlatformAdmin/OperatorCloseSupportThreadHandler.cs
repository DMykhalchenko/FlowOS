// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Modules.Platform.Application.PlatformAdmin;

public sealed record OperatorCloseSupportThreadCommand(OperatorContext Operator, Guid ConversationId, string? Reason);

/// <summary>«Закрити» on a support thread (D52-X41): only with a reason, which goes to the Audit; the counterpart's next message opens the thread again.</summary>
public sealed class OperatorCloseSupportThreadHandler
{
    private readonly OperatorAuditTrail _audit;
    private readonly IOperatorAuditRepository _auditStore;
    private readonly IOperatorSupportThreads _threads;

    public OperatorCloseSupportThreadHandler(OperatorAuditTrail audit, IOperatorAuditRepository auditStore, IOperatorSupportThreads threads)
    {
        _audit = audit;
        _auditStore = auditStore;
        _threads = threads;
    }

    public async Task HandleAsync(OperatorCloseSupportThreadCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Reason) || command.Reason.Trim().Length < Tenant.MinReasonLength)
            throw new InvalidOperationException(DomainErrorCodes.Tenant.ReasonRequired);

        _audit.StageChange(
            command.Operator, OperatorAuditActions.SupportClose, OperatorAuditSubjectKind.SupportThread, command.ConversationId, null, command.Reason.Trim());
        await _auditStore.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await _threads.CloseAsync(command.ConversationId, cancellationToken).ConfigureAwait(false);
    }
}
