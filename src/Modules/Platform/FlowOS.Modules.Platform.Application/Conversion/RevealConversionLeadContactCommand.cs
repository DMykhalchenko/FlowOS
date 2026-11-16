// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Conversion;
using FlowOS.BuildingBlocks.Application.Platform;

namespace FlowOS.Modules.Platform.Application.Conversion;

/// <summary>
/// The key «Показати контакт» (board <c>PlatformLeads</c>, DEC-323 K-L2): an operator reads one lead's contact in full.
/// It is a read that writes — the audit entry is staged and saved in the same call that returns the value, so a contact
/// is never shown without the record of who looked at it.
/// </summary>
public sealed record RevealConversionLeadContactCommand(ConversionLeadId LeadId, OperatorContext Operator, string Reason);

public sealed record RevealedLeadContact(LeadContactKind Kind, string Value);

public sealed class RevealConversionLeadContactHandler
{
    private readonly IConversionLeadRepository _repository;
    private readonly OperatorAuditTrail _audit;

    public RevealConversionLeadContactHandler(IConversionLeadRepository repository, OperatorAuditTrail audit)
    {
        _repository = repository;
        _audit = audit;
    }

    public async Task<RevealedLeadContact> HandleAsync(RevealConversionLeadContactCommand command, CancellationToken cancellationToken)
    {
        // DEC-306: a contact is never shown without the reason — it is asked for before the lead is even read.
        var reason = OperatorAuditReason.Require(command.Reason);

        var lead = await _repository.FindByIdAsync(command.LeadId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("conversion.lead_not_found");

        var contact = lead.RevealContact();

        _audit.StageChange(
            command.Operator,
            OperatorAuditActions.ConversionLeadsRevealContact,
            OperatorAuditSubjectKind.ConversionLead,
            command.LeadId.Value,
            subjectStudioId: null,
            reason: reason);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new RevealedLeadContact(contact.Kind, contact.Value);
    }
}
