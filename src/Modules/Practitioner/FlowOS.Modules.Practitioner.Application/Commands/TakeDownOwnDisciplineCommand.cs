// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Application.Commands;

// D49-D7a: a platform administrator takes a teacher's own discipline down with a reason. Who may call it is the caller's
// to enforce (the platform-admin policy on the Web side); the aggregate only refuses a discipline that is not an own one.
public sealed record TakeDownOwnDisciplineCommand(PractitionerProfileId ProfileId, string DisciplineName, string Reason, PlatformActorId Operator);

public sealed class TakeDownOwnDisciplineHandler
{
    private readonly IPractitionerProfileRepository _repository;
    private readonly TimeProvider _time;

    public TakeDownOwnDisciplineHandler(IPractitionerProfileRepository repository, TimeProvider time)
    {
        _repository = repository;
        _time = time;
    }

    public async Task<PractitionerProfileDto> HandleAsync(TakeDownOwnDisciplineCommand command, CancellationToken cancellationToken)
    {
        var profile = await _repository.FindAsync(command.ProfileId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("practitioner.profile_not_found");

        profile.TakeDownOwnDiscipline(command.DisciplineName, command.Reason, command.Operator, _time.GetUtcNow());

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return PractitionerProfileDto.From(profile);
    }
}
