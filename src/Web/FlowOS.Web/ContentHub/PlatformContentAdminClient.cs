// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Media;
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.ContentHub;

public interface IPlatformContentAdminClient
{
    Task<PagedResult<ContentPageListItemDto>> GetPagesAsync(PlatformActorId actorId, ContentPageStatus? status, int page, int pageSize, CancellationToken ct);
    Task<ContentPageDto?> GetPageAsync(PlatformActorId actorId, Guid id, CancellationToken ct);
    Task<ContentPageDto> CreatePageAsync(PlatformActorId actorId, string slug, string title, CancellationToken ct);
    Task<ContentPageDto> UpdatePageAsync(PlatformActorId actorId, Guid id, string title, IReadOnlyList<ContentBlockRequest> blocks, string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken ct);

    /// Uploads an OG/share image and returns its `/media/{ref}` URL — platform-scoped (#4846), matching
    /// the avatar (`PersonAvatarClient`): a platform content page has no tenant to scope to, and
    /// platform-scoped media is already policy-readable by any authenticated caller.
    Task<string> UploadOgImageAsync(PlatformActorId actorId, string contentType, Stream stream, CancellationToken ct);

    Task<ContentPageDto> ChangeSlugAsync(PlatformActorId actorId, Guid id, string slug, CancellationToken ct);
    Task<ContentPageDto> PublishAsync(PlatformActorId actorId, Guid id, CancellationToken ct);
    Task<ContentPageDto> UnpublishAsync(PlatformActorId actorId, Guid id, CancellationToken ct);
    Task<ContentPageDto> ArchiveAsync(PlatformActorId actorId, Guid id, CancellationToken ct);
}

// Each operation resolves its handler from a fresh DI child scope instead of constructor-injecting
// eight of them, so an overlapping read from one of the three content-hub pages that share this
// client never shares (and races on) the one circuit-scoped DbContext (#2453). See ADR-0014,
// StudioSettingsClient.
public sealed class PlatformContentAdminClient : IPlatformContentAdminClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PlatformContentAdminClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<PagedResult<ContentPageListItemDto>> GetPagesAsync(
        PlatformActorId actorId, ContentPageStatus? status, int page, int pageSize, CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetPlatformContentPagesQueryHandler>();
        return await handler.HandleAsync(
            new GetPlatformContentPagesQuery(actorId, status, PageRequest.Of(page, pageSize == 0 ? PageRequest.DefaultPageSize : pageSize)),
            ct).ConfigureAwait(false);
    }

    public async Task<ContentPageDto?> GetPageAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetPlatformContentPageQueryHandler>();
        return await handler.HandleAsync(new GetPlatformContentPageQuery(actorId, new ContentPageId(id)), ct).ConfigureAwait(false);
    }

    public async Task<ContentPageDto> CreatePageAsync(PlatformActorId actorId, string slug, string title, CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<CreatePlatformContentPageHandler>();
        return await handler.HandleAsync(new CreatePlatformContentPageCommand(actorId, slug, title), ct).ConfigureAwait(false);
    }

    public async Task<ContentPageDto> UpdatePageAsync(
        PlatformActorId actorId, Guid id, string title, IReadOnlyList<ContentBlockRequest> blocks,
        string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<UpdatePlatformContentPageHandler>();
        return await handler.HandleAsync(
            new UpdatePlatformContentPageCommand(actorId, new ContentPageId(id), title, blocks, metaTitle, metaDescription, ogImageUrl),
            ct).ConfigureAwait(false);
    }

    public async Task<string> UploadOgImageAsync(PlatformActorId actorId, string contentType, Stream stream, CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var uploads = scope.ServiceProvider.GetRequiredService<MediaUploadService>();

        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, ct).ConfigureAwait(false);

        var mediaRef = await uploads
            .UploadAsync(new MediaContent(buffer.ToArray(), contentType), MediaScope.ForPlatform(actorId), ct)
            .ConfigureAwait(false);

        return $"/media/{mediaRef.Key}";
    }

    public async Task<ContentPageDto> ChangeSlugAsync(PlatformActorId actorId, Guid id, string slug, CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ChangePlatformContentPageSlugHandler>();
        return await handler.HandleAsync(new ChangePlatformContentPageSlugCommand(actorId, new ContentPageId(id), slug), ct).ConfigureAwait(false);
    }

    public async Task<ContentPageDto> PublishAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<PublishPlatformContentPageHandler>();
        return await handler.HandleAsync(new PublishPlatformContentPageCommand(actorId, new ContentPageId(id)), ct).ConfigureAwait(false);
    }

    public async Task<ContentPageDto> UnpublishAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<UnpublishPlatformContentPageHandler>();
        return await handler.HandleAsync(new UnpublishPlatformContentPageCommand(actorId, new ContentPageId(id)), ct).ConfigureAwait(false);
    }

    public async Task<ContentPageDto> ArchiveAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ArchivePlatformContentPageHandler>();
        return await handler.HandleAsync(new ArchivePlatformContentPageCommand(actorId, new ContentPageId(id)), ct).ConfigureAwait(false);
    }
}
