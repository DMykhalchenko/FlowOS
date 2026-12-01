// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

// RequestedBy comes from the authenticated principal at the call site, and the right of the asker to ask (the viewer owns or administers the space and the person is a linked client of it; an open edge for a teacher) is proved
// by the Web client BEFORE this is called — Relationships knows no tenant, so nothing here can.
public sealed record SendContactRequestCommand(
    ContactAskerRef Asker,
    PlatformActorId RequestedBy,
    PlatformActorId StudentId,
    string? Reason);

// DEC-422 item 5. The checks that span more than one request, or more than one aggregate, live here because no single ContactRequest can see them.
public sealed class SendContactRequestHandler
{
    private readonly IContactRequestRepository _requests;
    private readonly IStudentProfileRepository _profiles;
    private readonly IEdgeRepository _edges;
    private readonly TimeProvider _clock;

    public SendContactRequestHandler(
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

    public async Task<ContactRequestId> HandleAsync(SendContactRequestCommand command, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();

        if (await _requests.HasOpenAsync(command.Asker, command.StudentId, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Relationships.ContactAskAlreadyOpen);

        // The waiting time after a decline counts over the asker, never over whoever pressed the button.
        var lastDeclined = await _requests.GetLastDeclinedAtAsync(command.Asker, command.StudentId, cancellationToken).ConfigureAwait(false);
        ContactRequest.EnsureMayAsk(lastDeclined, now);

        if (!await IsClosedToAsync(command.Asker, command.StudentId, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Relationships.ContactAlreadyShared);

        var request = ContactRequest.Ask(command.Asker, command.RequestedBy, command.StudentId, command.Reason, now);

        await _requests.AddAsync(request, cancellationToken).ConfigureAwait(false);
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return request.Id;
    }

    // «Closed to that asker» (DEC-422 item 1): a space reads what the person shares with spaces — a person with no profile reads as before the switch existed, the record's own phone (D52-V1, DEC-032) — and a teacher reads what an
    // open edge lets them see. A teacher with no edge, or a revoked one, has nothing open; the Web client has already refused the ones who may not ask at all.
    private async Task<bool> IsClosedToAsync(ContactAskerRef asker, PlatformActorId student, CancellationToken cancellationToken)
    {
        var profile = await _profiles.FindByActorAsync(student, cancellationToken).ConfigureAwait(false);

        if (asker.Kind == ContactAskerKind.Space)
        {
            var phone = profile is null || profile.ShareContactPhoneWithSpaces;
            var email = profile is { ShareContactEmailWithSpaces: true };
            return !phone && !email;
        }

        var edge = await _edges.FindTeacherEdgeAsync(new PlatformActorId(asker.Id), student, cancellationToken).ConfigureAwait(false);
        if (edge is null)
            return true;

        var canSeePhone = edge.CanSeeContact(TeacherContactDisclosureKind.Phone, profile?.ShareContactPhone ?? false);
        var canSeeEmail = edge.CanSeeContact(TeacherContactDisclosureKind.Email, profile?.ShareContactEmail ?? false);
        return !canSeePhone && !canSeeEmail;
    }
}
