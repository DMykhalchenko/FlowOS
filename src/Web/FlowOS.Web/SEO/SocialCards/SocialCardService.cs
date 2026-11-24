// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.Media;

namespace FlowOS.Web.SEO.SocialCards;

/// <summary>Where a page type's card model comes from: the public fields of one space, instructor or event, never anything of a student. One per kind (layer 3).</summary>
internal interface ISocialCardSource
{
    SocialCardKind Kind { get; }

    /// <summary>The model of the page with this id (a slug or a guid, as the page's own URL has it), or null when there is no such public page.</summary>
    Task<SocialCardModel?> FindAsync(string id, CancellationToken cancellationToken);
}

/// <summary>
/// Gives a card on its first request and keeps it as a file (#7545, owner D52-X20): the file is named by the hash of what the card shows, so a stored card is never stale and a changed page asks for
/// — and gets — a new one. A request whose hash is not the page's current hash is refused, which is how an old link to a changed page stops drawing anything.
/// </summary>
internal sealed class SocialCardService(IEnumerable<ISocialCardSource> sources, IMediaStore store, ILogger<SocialCardService> logger)
{
    // A render is about a second of one core; a crawler that asks for many pages at once must not take the host with it. The rest wait their turn.
    private static readonly SemaphoreSlim RenderGate = new(2, 2);

    /// <summary>The PNG of the card, or null when there is no such public page or the hash is not the page's current one.</summary>
    internal async Task<byte[]?> GetAsync(SocialCardKind kind, string id, string hash, CancellationToken cancellationToken)
    {
        var source = sources.FirstOrDefault(s => s.Kind == kind);
        if (source is null)
            return null;

        var model = await source.FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (model is null || !string.Equals(SocialCardKey.For(model), hash, StringComparison.Ordinal))
            return null;

        var key = MediaRef.From($"og-{SocialCardKey.Slug(kind)}-{hash}");
        var stored = await store.GetAsync(key, MediaVariant.Original, cancellationToken).ConfigureAwait(false);
        if (stored is not null)
            return stored.Bytes;

        await RenderGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Another request may have drawn it while this one waited.
            stored = await store.GetAsync(key, MediaVariant.Original, cancellationToken).ConfigureAwait(false);
            if (stored is not null)
                return stored.Bytes;

            var photo = await ReadPhotoAsync(model, cancellationToken).ConfigureAwait(false);
            var png = SocialCardRenderer.Render(model, photo);
            await store.PutAsync(key, MediaVariant.Original, new MediaContent(png, "image/png"), cancellationToken).ConfigureAwait(false);
            logger.LogInformation("Drew the {Kind} link card {Hash} ({Bytes} bytes)", kind, hash, png.Length);
            return png;
        }
        finally
        {
            RenderGate.Release();
        }
    }

    private async Task<byte[]?> ReadPhotoAsync(SocialCardModel model, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(model.PhotoRef))
            return null;

        var reference = MediaRef.From(model.PhotoRef);
        var content = await store.GetAsync(reference, MediaVariant.Medium, cancellationToken).ConfigureAwait(false)
                      ?? await store.GetAsync(reference, MediaVariant.Original, cancellationToken).ConfigureAwait(false);
        return content?.Bytes;
    }
}
