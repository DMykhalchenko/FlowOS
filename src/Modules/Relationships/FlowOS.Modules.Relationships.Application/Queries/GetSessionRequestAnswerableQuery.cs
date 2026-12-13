// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

// #12806 — the request behind a «Потребує дії» row, for whoever it was sent to: the teacher it names, or an owner or administrator of the space it names.
public sealed record GetSessionRequestAnswerableQuery(PlatformActorId ActorId, SessionInterestRequestId RequestId);

public sealed record SessionRequestAnswerableDto(
    Guid Id,
    PlatformActorId StudentId,
    bool ToSpace,
    bool IsOpen,
    SessionFormat Format,
    string? Discipline,
    SeekWhen When);

public sealed class GetSessionRequestAnswerableHandler
{
    private readonly ISessionInterestRequestRepository _requests;
    private readonly ISpaceAuthority _spaces;

    public GetSessionRequestAnswerableHandler(ISessionInterestRequestRepository requests, ISpaceAuthority spaces)
    {
        _requests = requests;
        _spaces = spaces;
    }

    // Null: no such request, or not this person's to answer — the two are not told apart.
    public async Task<SessionRequestAnswerableDto?> HandleAsync(GetSessionRequestAnswerableQuery query, CancellationToken cancellationToken)
    {
        var request = await _requests.FindAsync(query.RequestId, cancellationToken).ConfigureAwait(false);
        var theirs = request switch
        {
            null => false,
            { PractitionerId: { } teacher } => teacher == query.ActorId,
            { StudioHintId: { } space } => await _spaces.IsOwnerOrAdminAsync(query.ActorId, new TenantId(space), cancellationToken).ConfigureAwait(false),
            _ => false,
        };
        return theirs
            ? new SessionRequestAnswerableDto(
                request!.Id.Value, request.StudentId, request.PractitionerId is null, request.Status == RequestStatus.Open,
                request.Format, request.Discipline, request.When)
            : null;
    }
}
