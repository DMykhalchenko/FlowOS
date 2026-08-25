// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Practitioner.Application.Queries;

// TRC-ICAL-FEED-001 (#4405) — the practitioner-feed half of Task B (GetFeedTokenForActor). Null covers
// both "no such token" and "disabled" — the .ics endpoint 404s identically either way.
public sealed record GetPractitionerFeedTokenByValueQuery(FeedTokenValue TokenValue);

public sealed class GetPractitionerFeedTokenByValueHandler
{
    private readonly IPractitionerFeedTokenRepository _repository;

    public GetPractitionerFeedTokenByValueHandler(IPractitionerFeedTokenRepository repository) => _repository = repository;

    public async Task<PlatformActorId?> HandleAsync(GetPractitionerFeedTokenByValueQuery query, CancellationToken cancellationToken)
    {
        var token = await _repository.FindByValueAsync(query.TokenValue, cancellationToken).ConfigureAwait(false);
        return token is { IsActive: true } ? token.ActorId : null;
    }
}
