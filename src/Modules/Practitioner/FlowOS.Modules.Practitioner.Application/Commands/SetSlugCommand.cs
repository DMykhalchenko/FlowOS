// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Application.Commands;

public sealed record SetSlugCommand(PractitionerProfileId ProfileId, string Slug);

public sealed class SetSlugHandler
{
    private readonly IPractitionerProfileRepository _repository;

    public SetSlugHandler(IPractitionerProfileRepository repository)
        => _repository = repository;

    public async Task HandleAsync(SetSlugCommand command, CancellationToken cancellationToken)
    {
        var profile = await _repository.FindAsync(command.ProfileId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("practitioner.profile_not_found");

        // Parse BEFORE the lookup. FindBySlugAsync's EF implementation calls PractitionerSlug.From
        // inside the query predicate, so a malformed slug throws there — and EF re-wraps it as its own
        // "exception while evaluating a LINQ query parameter" InvalidOperationException, whose message
        // is not a domain error code. The caller localizes ex.Message, so the user would have been shown
        // an EF internal string instead of practitioner.slug_format_invalid.
        var slug = PractitionerSlug.From(command.Slug);

        var existing = await _repository.FindBySlugAsync(slug.Value, cancellationToken).ConfigureAwait(false);
        if (existing is not null && existing.Id != command.ProfileId)
            throw new InvalidOperationException("practitioner.slug_already_taken");

        profile.SetSlug(slug);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
