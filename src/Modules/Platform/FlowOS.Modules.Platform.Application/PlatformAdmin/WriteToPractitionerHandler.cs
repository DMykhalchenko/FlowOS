// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Modules.Platform.Application.PlatformAdmin;

public sealed record WriteToPractitionerCommand(OperatorContext Operator, Guid ActorId, string? Text, string? Reason);

/// <summary>
/// «Написати викладачу» on the operator's teacher directory (#13552, D37-T1, DEC-425): a message into the teacher's own thread «Підтримка FlowOS». The same rules as
/// <see cref="WriteToStudioOwnersHandler"/>: a REASON for every message, the audit entry written BEFORE the message goes, the reason never in the message.
/// </summary>
public sealed class WriteToPractitionerHandler
{
    private readonly OperatorAuditTrail _audit;
    private readonly IOperatorAuditRepository _auditStore;
    private readonly IOperatorSupportMessenger _messenger;

    public WriteToPractitionerHandler(OperatorAuditTrail audit, IOperatorAuditRepository auditStore, IOperatorSupportMessenger messenger)
    {
        _audit = audit;
        _auditStore = auditStore;
        _messenger = messenger;
    }

    public async Task<Guid> HandleAsync(WriteToPractitionerCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Reason) || command.Reason.Trim().Length < Tenant.MinReasonLength)
            throw new InvalidOperationException(DomainErrorCodes.Tenant.ReasonRequired);
        if (string.IsNullOrWhiteSpace(command.Text))
            throw new InvalidOperationException(DomainErrorCodes.Conversations.MessageEmpty);

        var teacher = PlatformActorId.From(command.ActorId);
        _audit.StageChange(command.Operator, OperatorAuditActions.PractitionersWrite, OperatorAuditSubjectKind.Practitioner, command.ActorId, null, command.Reason.Trim());
        await _auditStore.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return await _messenger.SendToPersonAsync(command.Operator.Actor, teacher, command.Text, cancellationToken).ConfigureAwait(false);
    }
}
