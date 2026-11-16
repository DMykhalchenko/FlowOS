// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Domain.Conversion;

namespace FlowOS.Modules.Platform.Application.Conversion;

/// <summary>
/// An operator records that they got in touch with a lead — or decided it needs no reply (#4076).
/// ResolvedBy is the operator's own <see cref="OperatorContext.Actor"/>, never a caller-supplied string (#6022).
/// </summary>
public sealed record ResolveConversionLeadCommand(ConversionLeadId LeadId, bool Answered, OperatorContext Operator, string Reason);

public sealed class ResolveConversionLeadHandler
{
    private readonly IConversionLeadRepository _repository;
    private readonly OperatorAuditTrail _audit;

    public ResolveConversionLeadHandler(IConversionLeadRepository repository, OperatorAuditTrail audit)
    {
        _repository = repository;
        _audit = audit;
    }

    public async Task HandleAsync(ResolveConversionLeadCommand command, CancellationToken cancellationToken)
    {
        // DEC-306: the reason is asked for before anything changes.
        var reason = OperatorAuditReason.Require(command.Reason);

        var lead = await _repository.FindByIdAsync(command.LeadId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("conversion.lead_not_found");

        if (command.Answered)
            lead.Answer(command.Operator.Actor, DateTimeOffset.UtcNow);
        else
            lead.Dismiss(command.Operator.Actor, DateTimeOffset.UtcNow);

        _audit.StageChange(
            command.Operator,
            command.Answered ? OperatorAuditActions.ConversionLeadsAnswer : OperatorAuditActions.ConversionLeadsDismiss,
            OperatorAuditSubjectKind.ConversionLead,
            command.LeadId.Value,
            subjectStudioId: null,
            reason: reason);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
