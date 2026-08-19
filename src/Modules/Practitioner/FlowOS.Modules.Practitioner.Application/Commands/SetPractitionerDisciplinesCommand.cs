// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Application.Commands;

public sealed record SetPractitionerDisciplinesCommand(
    PractitionerProfileId ProfileId,
    IReadOnlyList<(string Name, string Category)> Disciplines);

public sealed class SetPractitionerDisciplinesHandler
{
    private readonly IPractitionerProfileRepository _repository;
    private readonly IDisciplineTaxonomyReader _taxonomy;

    public SetPractitionerDisciplinesHandler(
        IPractitionerProfileRepository repository,
        IDisciplineTaxonomyReader taxonomy)
    {
        _repository = repository;
        _taxonomy = taxonomy;
    }

    public async Task<PractitionerProfileDto> HandleAsync(
        SetPractitionerDisciplinesCommand command,
        CancellationToken cancellationToken)
    {
        var profile = await _repository.FindAsync(command.ProfileId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("practitioner.profile_not_found");

        var disciplines = command.Disciplines.Select(d =>
        {
            if (!_taxonomy.TryGetElement(d.Name, out var elementStr)
                || !Enum.TryParse<DisciplineElement>(elementStr, out var element))
                throw new InvalidOperationException("practitioner.discipline_unknown");
            return new PractitionerDiscipline(d.Name, d.Category, element);
        }).ToList();

        profile.SetDisciplines(disciplines);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return PractitionerProfileDto.From(profile);
    }
}
