// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

// What the ASKER sees (DEC-422 item 2) and nothing more: never the reason, the time of the answer or the end of the waiting time. After «Відкрити» the contact shows through the ordinary disclosure gate, so the state is
// only «Opened» and the button is gone; after the waiting time the button is back, which reads as None. An ask nobody answered reads as Expired («запит без відповіді») and the button is back at once.
public enum ContactAskState
{
    None = 0,
    Sent = 1,
    Declined = 2,
    Opened = 3,
    Expired = 4,
}

public sealed record GetContactAskStateQuery(ContactAskerRef Asker, PlatformActorId StudentId);

public sealed class GetContactAskStateHandler
{
    private readonly IContactRequestRepository _requests;
    private readonly TimeProvider _clock;

    public GetContactAskStateHandler(IContactRequestRepository requests, TimeProvider? clock = null)
    {
        _requests = requests;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<ContactAskState> HandleAsync(GetContactAskStateQuery query, CancellationToken cancellationToken)
    {
        var latest = await _requests.GetLatestForPairAsync(query.Asker, query.StudentId, cancellationToken).ConfigureAwait(false);
        if (latest is null)
            return ContactAskState.None;

        return latest.Status switch
        {
            ContactRequestStatus.Open => ContactAskState.Sent,
            ContactRequestStatus.Opened => ContactAskState.Opened,
            ContactRequestStatus.Expired => ContactAskState.Expired,
            _ => latest.AnsweredAtUtc is { } answered && _clock.GetUtcNow() < answered + ContactRequest.WaitAfterDecline
                ? ContactAskState.Declined
                : ContactAskState.None,
        };
    }
}

// What the PERSON asked sees in the sheet «Запит контактів»: who asks, the reason, and when. The asker's name is the Web layer's to resolve (a space's name, a teacher's profile): Relationships knows neither.
public sealed record ContactRequestSheet(
    ContactRequestId RequestId,
    ContactAskerRef Asker,
    PlatformActorId RequestedBy,
    string? Reason,
    ContactRequestStatus Status,
    DateTimeOffset RequestedAtUtc);

public sealed record GetContactRequestForStudentQuery(ContactRequestId RequestId, PlatformActorId StudentId);

public sealed class GetContactRequestForStudentHandler
{
    private readonly IContactRequestRepository _requests;

    public GetContactRequestForStudentHandler(IContactRequestRepository requests) => _requests = requests;

    public async Task<ContactRequestSheet> HandleAsync(GetContactRequestForStudentQuery query, CancellationToken cancellationToken)
    {
        var request = await _requests.FindAsync(query.RequestId, cancellationToken).ConfigureAwait(false);
        if (request is null || request.StudentId != query.StudentId)
            throw new InvalidOperationException(DomainErrorCodes.Relationships.ContactAskNotFound);

        return new ContactRequestSheet(request.Id, request.Asker, request.RequestedBy, request.Reason, request.Status, request.RequestedAtUtc);
    }
}
