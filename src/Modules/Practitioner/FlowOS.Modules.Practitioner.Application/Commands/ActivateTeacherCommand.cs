// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Application.Commands;

// #8497 — what the BecomeTeacher sheet collects before a person becomes a teacher. A teacher is a
// platform actor (no TenantId), so the command is keyed by the actor, never by a studio.
public sealed record ActivateTeacherCommand(
    PlatformActorId ActorId,
    string DisplayName,
    IReadOnlyList<(string Name, string Category)> Disciplines,
    string Slug,
    string City);

public sealed class ActivateTeacherHandler
{
    private readonly IPractitionerProfileRepository _repository;
    private readonly IDisciplineTaxonomyReader _taxonomy;

    public ActivateTeacherHandler(IPractitionerProfileRepository repository, IDisciplineTaxonomyReader taxonomy)
    {
        _repository = repository;
        _taxonomy = taxonomy;
    }

    public async Task<PractitionerProfileDto> HandleAsync(ActivateTeacherCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        var profile = existing ?? PractitionerProfile.Create(command.ActorId, command.DisplayName);

        // Everything is checked on the in-memory aggregate before the first write, so a refused slug or
        // discipline leaves no half-activated profile behind.
        var slug = PractitionerSlug.From(command.Slug);
        var holder = await _repository.FindBySlugAsync(slug, cancellationToken).ConfigureAwait(false);
        if (holder is not null && holder.Id != profile.Id)
            throw new InvalidOperationException("practitioner.slug_already_taken");

        var disciplines = command.Disciplines.Select(d =>
        {
            if (!_taxonomy.TryGetElement(d.Name, out var elementStr)
                || !Enum.TryParse<DisciplineElement>(elementStr, out var element))
                throw new InvalidOperationException("practitioner.discipline_unknown");
            return new PractitionerDiscipline(d.Name, d.Category, element);
        }).ToList();

        profile.SetDisciplines(disciplines);
        profile.SetSlug(slug);
        profile.SetLocation(new Location(command.City));

        // Search and the public page read only Active profiles (#9517); a Suspended one stays suspended.
        if (profile.Status == PractitionerStatus.Draft)
            profile.Activate();

        if (existing is null)
            await _repository.AddAsync(profile, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return PractitionerProfileDto.From(profile);
    }
}
