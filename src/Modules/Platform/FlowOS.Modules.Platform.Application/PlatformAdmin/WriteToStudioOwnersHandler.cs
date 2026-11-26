// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Modules.Platform.Application.PlatformAdmin;

public sealed record WriteToStudioOwnersCommand(OperatorContext Operator, Guid StudioId, string? Text, string? Reason);

/// <summary>
/// «Написати власнику» on the operator's studio card (#7555, D34-K7, D52-X40, DEC-425): a message to the studio's owners and administrators in the space's thread
/// «Підтримка FlowOS». Every one carries a REASON (as long as every other operator action) and writes an operator audit entry, and the entry is written BEFORE the
/// message goes — an audit that fails, fails the write closed (ADR-0022): a message nobody recorded is the one outcome this handler must not have. The cost is the
/// other way round: a message that then fails leaves the entry of an attempt. The reason is for the Audit only; it never reaches the space.
/// </summary>
public sealed class WriteToStudioOwnersHandler
{
    private readonly IPlatformAdminStudioRepository _studios;
    private readonly OperatorAuditTrail _audit;
    private readonly IOperatorAuditRepository _auditStore;
    private readonly IOperatorSupportMessenger _messenger;

    public WriteToStudioOwnersHandler(
        IPlatformAdminStudioRepository studios, OperatorAuditTrail audit, IOperatorAuditRepository auditStore, IOperatorSupportMessenger messenger)
    {
        _studios = studios;
        _audit = audit;
        _auditStore = auditStore;
        _messenger = messenger;
    }

    public async Task<Guid> HandleAsync(WriteToStudioOwnersCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Reason) || command.Reason.Trim().Length < Tenant.MinReasonLength)
            throw new InvalidOperationException(DomainErrorCodes.Tenant.ReasonRequired);
        if (string.IsNullOrWhiteSpace(command.Text))
            throw new InvalidOperationException(DomainErrorCodes.Conversations.MessageEmpty);

        _ = await _studios.FindAsync(command.StudioId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");

        _audit.StageChange(
            command.Operator, OperatorAuditActions.StudiosWriteToOwner, OperatorAuditSubjectKind.Studio, command.StudioId, command.StudioId, command.Reason.Trim());
        await _auditStore.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return await _messenger
            .SendToSpaceAsync(command.Operator.Actor, new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(command.StudioId), command.Text, cancellationToken)
            .ConfigureAwait(false);
    }
}
