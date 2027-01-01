// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;

namespace FlowOS.Web.Media;

/// <summary>
/// The responsive sources of a stored photo. A page holds the plain <c>/media/{ref}</c> URL; the
/// browser should be handed the resized renditions (MediaRenditions), not the upload as
/// it came. A URL that is not a bare <c>/media/{ref}</c> (an external image, one already carrying a
/// query) is returned unchanged and gets no <c>srcset</c>. A page that is not the server's (the app)
/// names the server in <c>host</c>, and a stored photo is then asked from there.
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

    public static string? Src(string? url, MediaVariant variant = MediaVariant.Medium, string? host = null) =>
        IsBareMedia(url) ? host + Rendition(url!, variant) : url;

    public static string? SrcSet(string? url, string? host = null) =>
        IsBareMedia(url)
            ? string.Join(", ", Ladder.Select(r => $"{host}{Rendition(url!, r.Variant)} {r.Width}w"))
            : null;

    /// <summary>The photo as it is stored; an address of another site stays as it is.</summary>
    public static string? At(string? url, string? host) => url is ['/', ..] ? host + url : url;

    private static string Rendition(string url, MediaVariant variant) =>
        $"{url}?variant={variant.ToString().ToLowerInvariant()}&r={RenditionRevision}";

    private static bool IsBareMedia(string? url) =>
        url is not null && url.StartsWith(Prefix, StringComparison.Ordinal) && !url.Contains('?');
}
