// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record SetStudentLocationCommand(PlatformActorId ActorId, string City);

public sealed class SetStudentLocationHandler
{
    private readonly IStudentProfileRepository _repository;

    public SetStudentLocationHandler(IStudentProfileRepository repository)
        => _repository = repository;

    public async Task<StudentProfileDto> HandleAsync(
        SetStudentLocationCommand command,
        CancellationToken ct)
    {
        var profile = await _repository.FindByActorAsync(command.ActorId, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException("student.profile_not_found");

        profile.SetLocation(new Location(command.City));

        await _repository.SaveChangesAsync(ct).ConfigureAwait(false);
        return StudentProfileDto.From(profile);
    }
}
