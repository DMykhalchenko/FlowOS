// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;

namespace FlowOS.Modules.Relationships.Application.Commands;

// DEC-393 — the teacher's private note about one person. A person who is in the teacher's list but has no act yet (an accepted invitation) has no profile row, so the first note provisions it.
// Whether the person belongs to the teacher's list is the caller's to establish, as for every teacher action on a person (PEOPLE-004).
public sealed record SetTeacherClientNoteCommand(PlatformActorId TeacherId, PlatformActorId ClientActorId, string? Note);

public sealed class SetTeacherClientNoteHandler
{
    private readonly ITeacherClientRepository _repository;
    private readonly TimeProvider _time;

    public SetTeacherClientNoteHandler(ITeacherClientRepository repository, TimeProvider time)
    {
        _repository = repository;
        _time = time;
    }

    public async Task HandleAsync(SetTeacherClientNoteCommand command, CancellationToken cancellationToken)
    {
        var profile = await _repository.FindProfileAsync(command.TeacherId, command.ClientActorId, cancellationToken).ConfigureAwait(false);
        if (profile is null)
        {
            profile = TeacherClientProfile.ProvisionOnFirstContact(command.TeacherId, command.ClientActorId, displayLabel: null, _time.GetUtcNow());
            await _repository.AddProfileAsync(profile, cancellationToken).ConfigureAwait(false);
        }

        profile.SetNote(command.Note);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed record GetTeacherClientNoteQuery(PlatformActorId TeacherId, PlatformActorId ClientActorId);

public sealed class GetTeacherClientNoteHandler
{
    private readonly ITeacherClientRepository _repository;

    public GetTeacherClientNoteHandler(ITeacherClientRepository repository) => _repository = repository;

    public async Task<string?> HandleAsync(GetTeacherClientNoteQuery query, CancellationToken cancellationToken)
        => (await _repository.FindProfileAsync(query.TeacherId, query.ClientActorId, cancellationToken).ConfigureAwait(false))?.Note;
}
