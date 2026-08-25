// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Integrations.Application.Queries;

// TRC-ICAL-FEED-001 (#4405) — the studio-feed half of Task B (GetFeedTokenForActor in the parent
// blueprint): resolves the opaque URL token to the tenant that owns it. Null covers both "no such
// token" and "disabled" — the .ics endpoint must 404 identically either way (ical-feed-blueprint.md
// "Error and degraded-state handling"), so the distinction is not exposed here.
public sealed record GetTenantFeedTokenByValueQuery(FeedTokenValue TokenValue);

public sealed class GetTenantFeedTokenByValueHandler
{
    private readonly ITenantFeedTokenRepository _repository;

    public GetTenantFeedTokenByValueHandler(ITenantFeedTokenRepository repository) => _repository = repository;

    public async Task<TenantId?> HandleAsync(GetTenantFeedTokenByValueQuery query, CancellationToken cancellationToken)
    {
        var token = await _repository.FindByValueAsync(query.TokenValue, cancellationToken).ConfigureAwait(false);
        return token is { IsActive: true } ? token.TenantId : null;
    }
}
