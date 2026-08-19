// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Conversion;

namespace FlowOS.Modules.Platform.Application.Conversion;

/// <summary>
/// An operator records that they got in touch with a lead — or decided it needs no reply (#4076).
/// </summary>
public sealed record ResolveConversionLeadCommand(ConversionLeadId LeadId, bool Answered, string ResolvedBy);

public sealed class ResolveConversionLeadHandler
{
    private readonly IConversionLeadRepository _repository;

    public ResolveConversionLeadHandler(IConversionLeadRepository repository) => _repository = repository;

    public async Task HandleAsync(ResolveConversionLeadCommand command, CancellationToken cancellationToken)
    {
        var lead = await _repository.FindByIdAsync(command.LeadId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("conversion.lead_not_found");

        if (command.Answered)
            lead.Answer(command.ResolvedBy, DateTimeOffset.UtcNow);
        else
            lead.Dismiss(command.ResolvedBy, DateTimeOffset.UtcNow);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
