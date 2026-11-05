// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;

namespace FlowOS.Modules.Practitioner.Application.Commands;

// The teacher's own («своя») discipline (D49-D7): a name and a direction. The aggregate holds the length, the cap and the
// no-link rule; the catalogue is asked here whether the direction exists and whether the name repeats a system discipline
// (then the teacher is told to pick that one).
public sealed record AddOwnDisciplineCommand(PlatformActorId ActorId, string Name, string DirectionKey);

public sealed class AddOwnDisciplineHandler
{
    private readonly IPractitionerProfileRepository _repository;
    private readonly ICatalogueReader _catalogue;

    public AddOwnDisciplineHandler(IPractitionerProfileRepository repository, ICatalogueReader catalogue)
    {
        _repository = repository;
        _catalogue = catalogue;
    }

    public async Task<PractitionerProfileDto> HandleAsync(AddOwnDisciplineCommand command, CancellationToken cancellationToken)
    {
        var profile = await _repository.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("practitioner.profile_not_found");

        if (!_catalogue.GetGroups(CatalogueKind.Discipline).Any(g => string.Equals(g.Key, command.DirectionKey, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("practitioner.own_discipline_direction_unknown");

        var name = command.Name?.Trim() ?? string.Empty;
        if (_catalogue.GetAll(CatalogueKind.Discipline).Any(e => Spellings(e).Any(s => string.Equals(s, name, StringComparison.OrdinalIgnoreCase))))
            throw new InvalidOperationException("practitioner.own_discipline_is_system");

        profile.AddOwnDiscipline(name, command.DirectionKey);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return PractitionerProfileDto.From(profile);
    }

    private static IEnumerable<string> Spellings(CatalogueEntry entry) =>
        new[] { entry.Key, entry.NameUk, entry.NameEn }.Concat(entry.Synonyms ?? []);
}
