// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;

namespace FlowOS.Modules.Practitioner.Application.Commands;

// ★ / «з 2012» / «сертифікат або освіта» of one chosen discipline (D49-D11). All three are replaced together:
// a null year, a blank credential or IsMain = false clears that field.
public sealed record SetPractitionerDisciplineDetailCommand(
    PlatformActorId ActorId, string DisciplineName, bool IsMain, int? SinceYear, string? Credential);

public sealed class SetPractitionerDisciplineDetailHandler
{
    private readonly IPractitionerProfileRepository _repository;
    private readonly TimeProvider _time;

    public SetPractitionerDisciplineDetailHandler(IPractitionerProfileRepository repository, TimeProvider time)
    {
        _repository = repository;
        _time = time;
    }

    public async Task<PractitionerProfileDto> HandleAsync(
        SetPractitionerDisciplineDetailCommand command,
        CancellationToken cancellationToken)
    {
        var profile = await _repository.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("practitioner.profile_not_found");

        profile.SetDisciplineDetail(command.DisciplineName, command.IsMain, command.SinceYear, command.Credential, _time.GetUtcNow());

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return PractitionerProfileDto.From(profile);
    }
}
