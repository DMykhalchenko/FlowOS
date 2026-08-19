// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Platform.Domain.Conversion;

namespace FlowOS.Modules.Platform.Application.Conversion;

public sealed record CaptureConversionLeadCommand(
    string? Name,
    string? Email,
    string? City,
    string? Discipline,
    AttributionInfo? Attribution);

public sealed class CaptureConversionLeadHandler
{
    private readonly IConversionLeadRepository _repository;

    public CaptureConversionLeadHandler(IConversionLeadRepository repository) => _repository = repository;

    public async Task HandleAsync(CaptureConversionLeadCommand command, CancellationToken cancellationToken)
    {
        // (Email, City) idempotency: a public form is re-submitted from a stale tab, a back button, or a
        // double-tap, and none of those should mint a second lead. ConversionLead.Capture is the single
        // validation authority, so we only pre-normalize for the lookup when we actually have valid values to
        // look up by; an invalid email or blank city falls through to Capture's own typed throw.
        if (Email.TryCreate(command.Email, out var email))
        {
            var city = command.City?.Trim() ?? string.Empty;
            if (city.Length > 0
                && await _repository.FindByEmailAndCityAsync(email, city, cancellationToken).ConfigureAwait(false) is not null)
            {
                return;
            }
        }

        var lead = ConversionLead.Capture(
            command.Name, command.Email, command.City, command.Discipline, command.Attribution, DateTimeOffset.UtcNow);

        await _repository.AddAsync(lead, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
