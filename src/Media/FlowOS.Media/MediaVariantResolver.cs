// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;

namespace FlowOS.Media;

/// <summary>
/// Reads one rendition for serving. A photo uploaded before real resizing exists has only its
/// original, so a resized variant that is missing is rendered once from the original and stored;
/// every later read is a plain store hit. When no rendition applies (the photo is narrower than the
/// width, or does not decode) the original is served, so a variant request never 404s for an asset
/// that exists.
/// </summary>
public sealed class MediaVariantResolver(IMediaStore store)
{
    public async Task<MediaContent?> ResolveAsync(MediaRef reference, MediaVariant variant, CancellationToken cancellationToken = default)
    {
        var stored = await store.GetAsync(reference, variant, cancellationToken);
        if (stored is not null || variant is MediaVariant.Original)
            return stored;

        var original = await store.GetAsync(reference, MediaVariant.Original, cancellationToken);
        if (original is null)
            return null;

        if (!MediaRenditions.TryGetWidth(variant, out var width)
            || ImageResizer.Resize(original, width) is not { } rendition)
            return original;

        await store.PutAsync(reference, variant, rendition, cancellationToken);
        return rendition;
    }
}
