// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record SetStudentDisplayNameCommand(PlatformActorId ActorId, string DisplayName);

public sealed class SetStudentDisplayNameHandler
{
    private readonly IStudentProfileRepository _repository;

    public SetStudentDisplayNameHandler(IStudentProfileRepository repository)
        => _repository = repository;

    public async Task<StudentProfileDto> HandleAsync(
        SetStudentDisplayNameCommand command,
        CancellationToken ct)
    {
        var profile = await _repository.FindByActorAsync(command.ActorId, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException("student.profile_not_found");

        profile.SetDisplayName(command.DisplayName);

        await _repository.SaveChangesAsync(ct).ConfigureAwait(false);
        return StudentProfileDto.From(profile);
    }
}
