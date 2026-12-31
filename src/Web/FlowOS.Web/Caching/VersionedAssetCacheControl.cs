// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Web.Caching;

// The lifetime of an asset whose address says which bytes it holds (#13884). A year is given ONLY when the version in the address is
// the version of the file this process serves. An open page of the previous build can ask for `x.js?v=<old>` after a deploy and is
// answered with the new file: under a long lifetime the edge would keep the new bytes at the old address, and a rollback would then
// link to them. Such an answer, and one to a made-up version, must be revalidated.
public static partial class VersionedAssetCacheControl
{
    public const string Pinned = "public, max-age=31536000, immutable";
    public const string Revalidate = "no-cache";

    public static void Apply(HttpContext context, IHostEnvironment environment)
    {
        if (context.Request.Path.StartsWithSegments("/embed/v1"))
            context.Response.Headers.CacheControl = "public, max-age=300";
        // Not in Development: a file edited under a running server keeps the token it had at startup.
        else if (!environment.IsDevelopment() && For(context.Request.Path, context.Request.Query["v"]) is { } lifetime)
            context.Response.Headers.CacheControl = lifetime;
    }

    // Null: not an address this rule speaks for, and the response keeps the default.
    public static string? For(PathString path, string? version)
    {
        var relative = path.Value?.TrimStart('/') ?? string.Empty;

        // The library's scoped styles: the build writes the fingerprint into the NAME, and FlowOS.Web.styles.css imports it without a query.
        if (FingerprintedBundle().IsMatch(relative))
            return Pinned;

        if (string.IsNullOrEmpty(version) || !AssetVersion.Files.TryGetValue(relative, out var own))
            return null;

        return string.Equals(version, own, StringComparison.Ordinal) ? Pinned : Revalidate;
    }

    [GeneratedRegex(@"^[^/]+\.[a-z0-9]{10}\.bundle\.scp\.css$", RegexOptions.CultureInvariant)]
    private static partial Regex FingerprintedBundle();
}
