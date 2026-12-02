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

    // A public rendition is served immutable for a year and the CDN keeps it under its full URL, so a
    // rendition that was wrong when cached is only replaced by a new URL. Raise this when stored
    // renditions change; the endpoint ignores the parameter. 2: #11935, the pre-#9972 thumbnails that
    // were the original bytes.
    internal const int RenditionRevision = 2;

    public static string? Src(string? url, MediaVariant variant = MediaVariant.Medium) =>
        IsBareMedia(url) ? Rendition(url!, variant) : url;

    public static string? SrcSet(string? url) =>
        IsBareMedia(url)
            ? string.Join(", ", Ladder.Select(r => $"{Rendition(url!, r.Variant)} {r.Width}w"))
            : null;

    private static string Rendition(string url, MediaVariant variant) =>
        $"{url}?variant={variant.ToString().ToLowerInvariant()}&r={RenditionRevision}";

    private static bool IsBareMedia(string? url) =>
        url is not null && url.StartsWith(Prefix, StringComparison.Ordinal) && !url.Contains('?');
}
