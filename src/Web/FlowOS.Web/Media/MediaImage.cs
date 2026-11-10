// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.Media;

namespace FlowOS.Web.Media;

/// <summary>
/// The responsive sources of a stored photo. A page holds the plain <c>/media/{ref}</c> URL; the
/// browser should be handed the resized renditions (<see cref="MediaRenditions"/>), not the upload as
/// it came. A URL that is not a bare <c>/media/{ref}</c> (an external image, one already carrying a
/// query) is returned unchanged and gets no <c>srcset</c>.
/// </summary>
public static class MediaImage
{
    private const string Prefix = "/media/";

    private static readonly (MediaVariant Variant, int Width)[] Ladder =
    [
        (MediaVariant.Small, 480),
        (MediaVariant.Medium, 960),
        (MediaVariant.Large, 1600),
    ];

    public static string? Src(string? url, MediaVariant variant = MediaVariant.Medium) =>
        IsBareMedia(url) ? $"{url}?variant={variant.ToString().ToLowerInvariant()}" : url;

    public static string? SrcSet(string? url) =>
        IsBareMedia(url)
            ? string.Join(", ", Ladder.Select(r => $"{url}?variant={r.Variant.ToString().ToLowerInvariant()} {r.Width}w"))
            : null;

    private static bool IsBareMedia(string? url) =>
        url is not null && url.StartsWith(Prefix, StringComparison.Ordinal) && !url.Contains('?');
}
