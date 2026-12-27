// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>«Нагадати простору» (#13553). Audited with its reason like every step (DEC-306); the letters leave through the outbox.</summary>
public sealed record RemindPrivacySpacesCommand(PrivacyRequestId RequestId, OperatorContext Operator, string OperatorName, string? Note = null);

public sealed class RemindPrivacySpacesHandler(
    IPrivacyRequestRepository repository,
    OperatorAuditTrail audit,
    TimeProvider clock)
{
    public Task HandleAsync(RemindPrivacySpacesCommand command, CancellationToken cancellationToken)
        => PrivacyRequestConflict.RunAsync(async () =>
        {
            var reason = OperatorAuditReason.Require(command.Note);

            var request = await repository.FindByIdAsync(command.RequestId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("privacy.request_not_found");
            request.RemindSpaces(command.OperatorName, clock.GetUtcNow());

            audit.StageChange(
                command.Operator,
                OperatorAuditActions.PrivacySpacesReminded,
                OperatorAuditSubjectKind.PrivacyRequest,
                command.RequestId.Value,
                subjectStudioId: null,
                reason);

            await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        });
}
