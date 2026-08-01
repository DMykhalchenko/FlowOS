using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.ContentHub;

public interface IPublicPlatformContentClient
{
    Task<PublicContentPageDto?> GetPublishedPageAsync(PlatformActorId actorId, string pageSlug, CancellationToken ct);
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
}
