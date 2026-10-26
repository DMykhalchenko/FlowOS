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

/// <summary>An application from the board's form (DEC-312): the role, the space's name, a phone or a Telegram handle, the city.</summary>
public sealed record CaptureConversionRequestCommand(
    ConversionLeadRole Role,
    string? SpaceName,
    string? Contact,
    string? City,
    AttributionInfo? Attribution);

public sealed class CaptureConversionLeadHandler
{
    private readonly IConversionLeadRepository _repository;
    private readonly TimeProvider _time;

    public CaptureConversionLeadHandler(IConversionLeadRepository repository, TimeProvider time)
    {
        _repository = repository;
        _time = time;
    }

    public CaptureConversionLeadHandler(IConversionLeadRepository repository)
        : this(repository, TimeProvider.System)
    {
    }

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
            command.Name, command.Email, command.City, command.Discipline, command.Attribution, _time.GetUtcNow());

        await _repository.AddAsync(lead, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task HandleAsync(CaptureConversionRequestCommand command, CancellationToken cancellationToken)
    {
        // (Contact, City) idempotency, for the same reason as the (Email, City) one above: a stale tab, a back button
        // or a double tap must not mint a second lead. ConversionLead.CaptureRequest stays the validation authority.
        if (LeadContact.TryParse(command.Contact, out var contact))
        {
            var city = command.City?.Trim() ?? string.Empty;
            if (city.Length > 0
                && await _repository.FindByContactAndCityAsync(contact, city, cancellationToken).ConfigureAwait(false) is not null)
            {
                return;
            }
        }

        var lead = ConversionLead.CaptureRequest(
            command.Role, command.SpaceName, command.Contact, command.City, command.Attribution, _time.GetUtcNow());

        await _repository.AddAsync(lead, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
