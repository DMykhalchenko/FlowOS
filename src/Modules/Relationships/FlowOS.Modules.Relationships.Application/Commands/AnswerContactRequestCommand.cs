// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

// StudentId is the acting person, from the authenticated principal at the call site: a request addressed to someone else answers «not found», the same as a missing one, so a guessed id reveals nothing.
public sealed record OpenContactRequestCommand(ContactRequestId RequestId, PlatformActorId StudentId, bool Phone, bool Email);

public sealed record DeclineContactRequestCommand(ContactRequestId RequestId, PlatformActorId StudentId);

// «Відкрити» (DEC-422 item 6): the person's one switch turns on for every teacher and every space for the chosen channels, and an override of «no» on the asking teacher's edge is cleared — a per-teacher override can only narrow
// (DEC-283), and the person has just said yes to this asker. All in one scoped context, so the request, the profile and the edge commit together or not at all.
public sealed class OpenContactRequestHandler
{
    private readonly IContactRequestRepository _requests;
    private readonly IStudentProfileRepository _profiles;
    private readonly IEdgeRepository _edges;
    private readonly TimeProvider _clock;

    public OpenContactRequestHandler(
        IContactRequestRepository requests,
        IStudentProfileRepository profiles,
        IEdgeRepository edges,
        TimeProvider? clock = null)
    {
        _requests = requests;
        _profiles = profiles;
        _edges = edges;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(OpenContactRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await _requests.FindAsync(command.RequestId, cancellationToken).ConfigureAwait(false);
        if (request is null || request.StudentId != command.StudentId)
            throw new InvalidOperationException(DomainErrorCodes.Relationships.ContactAskNotFound);

        var now = _clock.GetUtcNow();
        request.Open(command.Phone, command.Email, now);

        var profile = await _profiles.FindByActorAsync(command.StudentId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("student.profile_not_found");

        if (command.Phone)
            profile.SetContactShared(TeacherContactDisclosureKind.Phone, shared: true, now, withSpaces: true);
        if (command.Email)
            profile.SetContactShared(TeacherContactDisclosureKind.Email, shared: true, now, withSpaces: true);

        if (request.Asker.Kind == ContactAskerKind.Teacher)
        {
            var edge = await _edges.FindTeacherEdgeAsync(new PlatformActorId(request.Asker.Id), command.StudentId, cancellationToken).ConfigureAwait(false);

            // A revoked channel is terminal (INV-REL-007) and refuses an override, so there is nothing to clear on it — whether such a teacher may ask at all is the owner's question 11 of DEC-422.
            if (edge is { IsChannelOpen: true })
            {
                if (command.Phone && edge.PhoneDisclosureOverride == false)
                    edge.SetContactDisclosureOverride(TeacherContactDisclosureKind.Phone, show: null, now);
                if (command.Email && edge.EmailDisclosureOverride == false)
                    edge.SetContactDisclosureOverride(TeacherContactDisclosureKind.Email, show: null, now);
            }
        }

        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

// «Не зараз».
public sealed class DeclineContactRequestHandler
{
    private readonly IContactRequestRepository _requests;
    private readonly TimeProvider _clock;

    public DeclineContactRequestHandler(IContactRequestRepository requests, TimeProvider? clock = null)
    {
        _requests = requests;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(DeclineContactRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await _requests.FindAsync(command.RequestId, cancellationToken).ConfigureAwait(false);
        if (request is null || request.StudentId != command.StudentId)
            throw new InvalidOperationException(DomainErrorCodes.Relationships.ContactAskNotFound);

        request.Decline(_clock.GetUtcNow());
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
