// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.SEO;

// #4858. The default social-share card, and the one place that turns a stored media path into the
// ABSOLUTE url a crawler can fetch. Both halves are here because both have already gone wrong once:
// #4384 downgraded the landing's `twitter:card` to `summary` for want of an asset, and #3884 had to
// state on each public page that a `/media/{key}` path is not something a crawler can resolve.
//
// The asset is produced outside this repository (the marketing repo owns its HTML source and the
// render command, so role variants and copy changes do not become code changes) and committed here as
// a static file, because a share preview must not depend on a second origin being up.
internal static class SocialImage
{
    /// <summary>Site-root-relative path to the default platform share card (1200x630).</summary>
    internal const string DefaultPath = "/brand/og-default.png";

    /// <summary>
    /// A root-relative path made absolute against the site's base uri — what `og:image` requires.
    /// </summary>
    internal static string Absolute(string baseUri, string rootRelativePath) =>
        baseUri.TrimEnd('/') + rootRelativePath;

    /// <summary>The default card, absolute. Used wherever a surface has no image of its own.</summary>
    internal static string Default(string baseUri) => Absolute(baseUri, DefaultPath);

    /// <summary>Site-root-relative path for a stored media reference — the one place this convention is spelled out.</summary>
    internal static string MediaPath(string mediaRef) => "/media/" + mediaRef;

    /// <summary>
    /// The image a share card actually uses: the host's own absolute URL when set, else the page's
    /// first image block made absolute, else the platform default (#4845 — a host who fills nothing
    /// still ships a correct card, rather than the surface omitting og:image entirely).
    /// </summary>
    internal static string Resolve(string baseUri, string? explicitUrl, string? mediaRef) =>
        explicitUrl ?? (mediaRef is { Length: > 0 } r ? Absolute(baseUri, MediaPath(r)) : Default(baseUri));
}
