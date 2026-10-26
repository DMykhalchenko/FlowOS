// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Conversion;
using FlowOS.BuildingBlocks.Application.Platform;

namespace FlowOS.Modules.Platform.Application.Conversion;

/// <summary>The steps after «звʼязалися» that the lead panel records (board <c>PlatformLeads</c>, DEC-323 D37-L1).</summary>
public enum ConversionLeadStep
{
    ScheduleMoved = 1,
    BookingShown = 2,
    SpaceCreated = 3,
}

/// <summary>
/// An operator records the next step taken for an applicant. «Звʼязалися» and «не зараз» are
/// <see cref="ResolveConversionLeadCommand"/>; the actor is the operator's own <see cref="OperatorContext.Actor"/>.
/// </summary>
public sealed record AdvanceConversionLeadCommand(ConversionLeadId LeadId, ConversionLeadStep Step, OperatorContext Operator);

public sealed class AdvanceConversionLeadHandler
{
    private readonly IConversionLeadRepository _repository;
    private readonly OperatorAuditTrail _audit;

    public AdvanceConversionLeadHandler(IConversionLeadRepository repository, OperatorAuditTrail audit)
    {
        _repository = repository;
        _audit = audit;
    }

    public async Task HandleAsync(AdvanceConversionLeadCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var lead = await _repository.FindByIdAsync(command.LeadId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("conversion.lead_not_found");

        string action;
        switch (command.Step)
        {
            case ConversionLeadStep.ScheduleMoved:
                lead.MarkScheduleMoved(command.Operator.Actor, now);
                action = OperatorAuditActions.ConversionLeadsScheduleMoved;
                break;
            case ConversionLeadStep.BookingShown:
                lead.ShowBooking(command.Operator.Actor, now);
                action = OperatorAuditActions.ConversionLeadsBookingShown;
                break;
            case ConversionLeadStep.SpaceCreated:
                lead.CloseWithSpace(command.Operator.Actor, now);
                action = OperatorAuditActions.ConversionLeadsSpaceCreated;
                break;
            default:
                throw new InvalidOperationException("conversion.step_invalid");
        }

        _audit.StageChange(
            command.Operator, action, OperatorAuditSubjectKind.ConversionLead, command.LeadId.Value, subjectStudioId: null, reason: null);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
