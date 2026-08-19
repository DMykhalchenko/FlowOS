// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;

namespace FlowOS.Media;

/// <summary>
/// MVP variant generator: emits <see cref="MediaVariant.Original"/> and an addressable
/// <see cref="MediaVariant.Thumbnail"/> that reuses the original bytes. The thumbnail is a
/// real, addressable rendition but is **not** downscaled yet — real pixel-resizing replaces
/// this implementation behind <see cref="IMediaVariantGenerator"/> with the R2/serving work,
/// with no caller change (ADR-0011 / docs/architecture/media-capability.md).
/// </summary>
public sealed class PassthroughMediaVariantGenerator : IMediaVariantGenerator
{
    public IReadOnlyDictionary<MediaVariant, MediaContent> Generate(MediaContent original) =>
        new Dictionary<MediaVariant, MediaContent>
        {
            [MediaVariant.Original] = original,
            [MediaVariant.Thumbnail] = original,
        };
}
