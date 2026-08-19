// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.ContentHub;

public interface IPublicPlatformContentClient
{
    Task<PublicContentPageDto?> GetPublishedPageAsync(PlatformActorId actorId, string pageSlug, CancellationToken ct);

    Task<IReadOnlyList<PublicContentPageLink>> ListPublishedPagesAsync(PlatformActorId actorId, CancellationToken ct);
}

// Resolves its handler from a fresh DI child scope instead of constructor-injecting it, so
// overlapping calls from a page and its children never share (and race on) the one
// circuit-scoped DbContext — the hazard behind #2453. See ADR-0014.
public sealed class PublicPlatformContentClient : IPublicPlatformContentClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PublicPlatformContentClient(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<PublicContentPageDto?> GetPublishedPageAsync(PlatformActorId actorId, string pageSlug, CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetPublishedPlatformPageBySlugQueryHandler>();
        return await handler.HandleAsync(new GetPublishedPlatformPageBySlugQuery(actorId, pageSlug), ct).ConfigureAwait(false);
    }

    // The practitioner profile's "Сторінки" region (#3720) — the actor-scoped twin of
    // `PublicContentClient.ListPublishedPagesAsync`, and it obeys the same two rules: the
    // `Published` filter is passed explicitly (a null filter means EVERY status, drafts included),
    // and the page size is a bound rather than the first page of something the visitor can page
    // through. See that method for the full reasoning.
    public async Task<IReadOnlyList<PublicContentPageLink>> ListPublishedPagesAsync(
        PlatformActorId actorId, CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetPlatformContentPagesQueryHandler>();

        var result = await handler.HandleAsync(
            new GetPlatformContentPagesQuery(actorId, ContentPageStatus.Published, PageRequest.Of(1, PublicContentClient.MaxLinks)),
            ct).ConfigureAwait(false);

        return result.Items.Select(p => new PublicContentPageLink(p.Slug, p.Title)).ToList();
    }
}
