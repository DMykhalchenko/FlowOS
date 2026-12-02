// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;

namespace FlowOS.Media;

/// <summary>
/// Reads one rendition for serving. A photo uploaded before real resizing exists has only its
/// original, so a resized variant that is missing is rendered once from the original and stored;
/// every later read is a plain store hit. When no rendition applies (the photo is narrower than the
/// width, or does not decode) the original is served, so a variant request never 404s for an asset
/// that exists. A stored rendition wider than its width is a pre-#9972 copy of the original and is
/// rendered again the same way.
/// </summary>
public sealed class MediaVariantResolver(IMediaStore store)
{
    public async Task<MediaContent?> ResolveAsync(MediaRef reference, MediaVariant variant, CancellationToken cancellationToken = default)
    {
        var stored = await store.GetAsync(reference, variant, cancellationToken);
        if (variant is MediaVariant.Original || (stored is not null && !IsStale(stored, variant)))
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

    // Before #9972 the upload stored the original bytes under Thumbnail as well (the passthrough
    // generator), so a stored rendition is not proof of a resized one (#11935). A rendition is never
    // wider than its width, so a wider one is such a copy and is rendered again over it.
    private static bool IsStale(MediaContent stored, MediaVariant variant) =>
        MediaRenditions.TryGetWidth(variant, out var width)
        && ImageResizer.UprightWidth(stored) is { } storedWidth
        && storedWidth > width;
}
