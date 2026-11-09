// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;

namespace FlowOS.Media;

/// <summary>
/// Emits <see cref="MediaVariant.Original"/> plus a real downscaled WebP rendition per width in
/// <see cref="MediaRenditions"/>. A width the photo is already narrower than is left out, and an
/// undecodable file yields the original alone — serving falls back to it (see
/// <see cref="MediaVariantResolver"/>).
/// </summary>
public sealed class SkiaMediaVariantGenerator : IMediaVariantGenerator
{
    public IReadOnlyDictionary<MediaVariant, MediaContent> Generate(MediaContent original)
    {
        var variants = new Dictionary<MediaVariant, MediaContent> { [MediaVariant.Original] = original };
        foreach (var variant in MediaRenditions.Resized)
        {
            MediaRenditions.TryGetWidth(variant, out var width);
            if (ImageResizer.Resize(original, width) is { } rendition)
                variants[variant] = rendition;
        }

        return variants;
    }
}
