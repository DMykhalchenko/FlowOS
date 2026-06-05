using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Application.Commands;

public sealed record RemoveDisciplineCommand(PractitionerProfileId ProfileId, string Name, string Category);

public sealed class RemoveDisciplineHandler
{
    private readonly IPractitionerProfileRepository _repository;

    public RemoveDisciplineHandler(IPractitionerProfileRepository repository)
        => _repository = repository;

    public async Task<PractitionerProfileDto> HandleAsync(
        RemoveDisciplineCommand command,
        CancellationToken cancellationToken)
    {
        var profile = await _repository.FindAsync(command.ProfileId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("practitioner.profile_not_found");

        profile.RemoveDiscipline(new PractitionerDiscipline(command.Name, command.Category));

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return PractitionerProfileDto.From(profile);
    }
}
