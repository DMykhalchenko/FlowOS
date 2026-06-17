using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Application.Queries;

namespace FlowOS.Web.ContentHub;

public interface IPublicPlatformContentClient
{
    Task<PublicContentPageDto?> GetPublishedPageAsync(PlatformActorId actorId, string pageSlug, CancellationToken ct);
}

public sealed class PublicPlatformContentClient : IPublicPlatformContentClient
{
    private readonly GetPublishedPlatformPageBySlugQueryHandler _handler;

    public PublicPlatformContentClient(GetPublishedPlatformPageBySlugQueryHandler handler)
        => _handler = handler;

    public Task<PublicContentPageDto?> GetPublishedPageAsync(PlatformActorId actorId, string pageSlug, CancellationToken ct)
        => _handler.HandleAsync(new GetPublishedPlatformPageBySlugQuery(actorId, pageSlug), ct);
}
