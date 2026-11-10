// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;

namespace FlowOS.Media;

/// <summary>The pixel width each resized <see cref="MediaVariant"/> is rendered at.</summary>
public static class MediaRenditions
{
    private static readonly IReadOnlyDictionary<MediaVariant, int> Widths = new Dictionary<MediaVariant, int>
    {
        [MediaVariant.Thumbnail] = 320,
        [MediaVariant.Small] = 480,
        [MediaVariant.Medium] = 960,
        [MediaVariant.Large] = 1600,
    };

    public static IReadOnlyCollection<MediaVariant> Resized => Widths.Keys.ToArray();

    public static bool TryGetWidth(MediaVariant variant, out int width) => Widths.TryGetValue(variant, out width);
}
