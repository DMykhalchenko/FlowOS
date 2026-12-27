// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>
/// An operator records that they discharged — or refused — a privacy request (#3860).
/// </summary>
/// <remarks>
/// This command records work that happened OUTSIDE the system. It performs no erasure and no export:
/// what to erase versus anonymise per module is an unresolved owner ruling, and a command that quietly
/// deleted across Booking, Attendance, CRM, Payments and the trust ledger would be pre-empting it
/// irreversibly. Until that ruling exists, the honest mechanism is a human doing the work and the product
/// keeping an auditable record of who did it and when.
/// </remarks>
public sealed record ResolvePrivacyRequestCommand(
    PrivacyRequestId RequestId,
    bool Completed,
    string ResolvedBy,
    string? Note,
    string? ArtifactReference,
    OperatorContext? Operator);

public sealed class ResolvePrivacyRequestHandler
{
    private readonly IPrivacyRequestRepository _repository;
    private readonly OperatorAuditTrail _audit;

    public ResolvePrivacyRequestHandler(IPrivacyRequestRepository repository, OperatorAuditTrail audit)
    {
        _repository = repository;
        _audit = audit;
    }

    public Task HandleAsync(ResolvePrivacyRequestCommand command, CancellationToken cancellationToken)
        => PrivacyRequestConflict.RunAsync(async () =>
        {
            // DEC-306: an operator's resolution carries a reason — asked for before anything changes. The system closing a delivered export has no operator
            // and no reason to give.
            string? auditReason = command.Operator is null ? null : OperatorAuditReason.Require(command.Note);

            var request = await _repository.FindByIdAsync(command.RequestId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("privacy.request_not_found");

            // DEC-303: a deletion is not closed by a note — it is executed, after every step (AdvancePrivacyRequestStepHandler). A refusal still is.
            if (command.Completed && request.RequestType == PrivacyRequestType.AccountDeletion)
                throw new InvalidOperationException("privacy.steps_incomplete");

            if (command.Completed)
                request.Complete(command.ResolvedBy, command.Note, DateTimeOffset.UtcNow, command.ArtifactReference);
            else
                request.Reject(command.ResolvedBy, command.Note ?? string.Empty, DateTimeOffset.UtcNow);

            // Operator has NO default: a caller must write `Operator: null` to resolve without one, so leaving it
            // out by accident does not compile (ADR-0022). Null is the system resolver (a delivered data-export closes its own request) — there is
            // no operator to attribute it to, and inventing one would be a false entry. Every human path passes one.
            if (command.Operator is { } @operator && auditReason is not null)
            {
                _audit.StageChange(
                    @operator,
                    command.Completed ? OperatorAuditActions.PrivacyComplete : OperatorAuditActions.PrivacyReject,
                    OperatorAuditSubjectKind.PrivacyRequest,
                    command.RequestId.Value,
                    subjectStudioId: null,
                    auditReason);
            }

            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        });
}
