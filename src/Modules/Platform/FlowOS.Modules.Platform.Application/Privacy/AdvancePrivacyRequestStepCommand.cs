// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>
/// An operator does one step of an account-deletion request (DEC-303, D34-P2). The operator is required, not optional:
/// a step is something a person did, and every one is an audit entry (DEC-306) written in the same unit of work as the step.
/// </summary>
/// <remarks>
/// <paramref name="Notified"/> and <paramref name="Total"/> are read only for <see cref="PrivacyRequestStepKind.SpacesNotified"/>
/// («N of M»); the other steps ignore them.
/// </remarks>
public sealed record AdvancePrivacyRequestStepCommand(
    PrivacyRequestId RequestId,
    PrivacyRequestStepKind Step,
    OperatorContext Operator,
    string OperatorName,
    int Notified = 0,
    int Total = 0,
    string? Note = null);

public sealed class AdvancePrivacyRequestStepHandler(
    IPrivacyRequestRepository repository,
    OperatorAuditTrail audit,
    TimeProvider clock)
{
    public Task HandleAsync(AdvancePrivacyRequestStepCommand command, CancellationToken cancellationToken)
        => PrivacyRequestConflict.RunAsync(async () =>
        {
            // DEC-306: every step is done for a reason, asked for before anything changes.
            var reason = OperatorAuditReason.Require(command.Note);

            var request = await repository.FindByIdAsync(command.RequestId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("privacy.request_not_found");
            var now = clock.GetUtcNow();

            string action;
            switch (command.Step)
            {
                case PrivacyRequestStepKind.Confirmed:
                    request.ConfirmIdentity(command.OperatorName, now);
                    action = OperatorAuditActions.PrivacyStepConfirmed;
                    break;
                case PrivacyRequestStepKind.Found:
                    request.RecordFound(command.OperatorName, now);
                    action = OperatorAuditActions.PrivacyStepFound;
                    break;
                case PrivacyRequestStepKind.SpacesNotified:
                    request.RecordSpacesNotified(command.OperatorName, command.Notified, command.Total, now);
                    action = OperatorAuditActions.PrivacyStepSpacesNotified;
                    break;
                case PrivacyRequestStepKind.Executed:
                    request.ExecuteDeletion(command.OperatorName, reason, now);
                    action = OperatorAuditActions.PrivacyStepExecuted;
                    break;
                default:
                    throw new InvalidOperationException("privacy.unknown_step");
            }

            audit.StageChange(
                command.Operator,
                action,
                OperatorAuditSubjectKind.PrivacyRequest,
                command.RequestId.Value,
                subjectStudioId: null,
                command.Step == PrivacyRequestStepKind.SpacesNotified ? $"{command.Notified} of {command.Total} · {reason}" : reason);

            await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        });
}
