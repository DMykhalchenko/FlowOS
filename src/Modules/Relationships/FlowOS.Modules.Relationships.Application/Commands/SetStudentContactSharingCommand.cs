// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

// DEC-391 — the switch beside the phone / e-mail in «Безпека»: whether teachers with an open link see that channel of the
// account. A per-teacher override (SetEdgeContactDisclosureCommand) can only narrow what this allows.
public sealed record SetStudentContactSharingCommand(PlatformActorId ActorId, TeacherContactDisclosureKind Channel, bool Shared, bool WithSpaces = false);

public sealed class SetStudentContactSharingHandler
{
    private readonly IStudentProfileRepository _repository;
    private readonly TimeProvider _clock;

    public SetStudentContactSharingHandler(IStudentProfileRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(SetStudentContactSharingCommand command, CancellationToken ct)
    {
        var profile = await _repository.FindByActorAsync(command.ActorId, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException("student.profile_not_found");

        profile.SetContactShared(command.Channel, command.Shared, _clock.GetUtcNow(), command.WithSpaces);

        await _repository.SaveChangesAsync(ct).ConfigureAwait(false);
    }
}
