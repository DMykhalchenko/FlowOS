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

        // Throwing parse, deliberately: this is the editor, and the person typing the handle is owed
        // the reason it was refused (practitioner.slug_format_invalid vs _length_invalid), which the
        // caller localizes from ex.Message. TryFrom would collapse those into a silent nothing.
        var slug = PractitionerSlug.From(command.Slug);

        var existing = await _repository.FindBySlugAsync(slug, cancellationToken).ConfigureAwait(false);
        if (existing is not null && existing.Id != command.ProfileId)
            throw new InvalidOperationException("practitioner.slug_already_taken");

        profile.SetSlug(slug);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
