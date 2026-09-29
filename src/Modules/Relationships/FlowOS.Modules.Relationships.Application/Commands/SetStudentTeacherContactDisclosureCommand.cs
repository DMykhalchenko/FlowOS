// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record SetStudentTeacherContactDisclosureCommand(
    PlatformActorId ActorId,
    TeacherContactDisclosureKind Kind,
    string? RawValue);

public sealed class SetStudentTeacherContactDisclosureHandler
{
    private readonly IStudentProfileRepository _repository;

    public SetStudentTeacherContactDisclosureHandler(IStudentProfileRepository repository)
        => _repository = repository;

    public async Task<StudentProfileDto> HandleAsync(
        SetStudentTeacherContactDisclosureCommand command,
        CancellationToken ct)
    {
        var profile = await _repository.FindByActorAsync(command.ActorId, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException("student.profile_not_found");

        profile.SetTeacherContactDisclosure(command.Kind, command.RawValue);

        await _repository.SaveChangesAsync(ct).ConfigureAwait(false);
        return StudentProfileDto.From(profile);
    }
}
