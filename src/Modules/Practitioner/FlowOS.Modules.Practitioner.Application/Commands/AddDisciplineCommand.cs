// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Application.Commands;

public sealed record AddDisciplineCommand(PractitionerProfileId ProfileId, string Name, string Category);

public sealed class AddDisciplineHandler
{
    private readonly IPractitionerProfileRepository _repository;
    private readonly IDisciplineTaxonomyReader _taxonomy;

    public AddDisciplineHandler(IPractitionerProfileRepository repository, IDisciplineTaxonomyReader taxonomy)
    {
        _repository = repository;
        _taxonomy = taxonomy;
    }

    public async Task<PractitionerProfileDto> HandleAsync(
        AddDisciplineCommand command,
        CancellationToken cancellationToken)
    {
        var profile = await _repository.FindAsync(command.ProfileId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("practitioner.profile_not_found");

        if (!_taxonomy.TryGetElement(command.Name, out var elementStr)
            || !Enum.TryParse<DisciplineElement>(elementStr, out var element))
            throw new InvalidOperationException("practitioner.discipline_unknown");

        profile.AddDiscipline(new PractitionerDiscipline(command.Name, command.Category, element));

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return PractitionerProfileDto.From(profile);
    }
}
