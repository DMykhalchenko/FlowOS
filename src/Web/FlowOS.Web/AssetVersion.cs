// SPDX-License-Identifier: Apache-2.0
using System.Reflection;
using System.Text;
using Microsoft.AspNetCore.Hosting;

namespace FlowOS.Web;

// Cache-busting token for hand-linked static assets (css/app.css, css/radzen-theme.css,
// js/theme.js, js/app.js, js/feed-focus.js, js/share.js, and the scoped bundle
// FlowOS.Web.styles.css) —
// VersionedAssets below is the authoritative list. Unlike the framework
// fingerprinted import, these are linked by a plain path, so browsers (and the Cloudflare edge)
// heuristically cache them and a CSS/JS change ships stale to returning users until a hard reload
// (#1137). Appending ?v=Current busts that cache.
//
// The token folds together the build's InformationalVersion AND a hash of the served asset bytes.
// The asset hash is the load-bearing signal: it changes iff one of the linked files changes, so a
// fix can never ship stale even when the build does not stamp a unique InformationalVersion — which
// is exactly what #1796 found (the deploy never passed --build-arg VERSION, freezing the token at
// FNV("0.0.0-dev") = 14f7d90d across every deploy).
internal static class AssetVersion
{
    private const uint FnvOffset = 2166136261;
    private const uint FnvPrime = 16777619;

    // Hand-linked static assets, relative to the web root. Editing any scoped component CSS lands in
    // FlowOS.Web.styles.css, so hashing that bundle covers every scoped-style change in one file.
    private static readonly string[] VersionedAssets =
    [
        "css/radzen-theme.css",
        "css/app.css",
        "FlowOS.Web.styles.css",
        "manifest.webmanifest",
        "js/theme.js",
        "js/app.js",
        "js/feed-focus.js",
        "js/share.js",
        "js/sw-register.js",
        "service-worker.js",
    ];

    // Version-only fallback until Initialize folds in the asset bytes at startup.
    private static string _current = Token(env: null);

    public static string Current => _current;

    // Call once during startup (before the host serves requests) so the token reflects the deployed
    // asset content. Reading the bytes once at boot is negligible.
    public static void Initialize(IWebHostEnvironment env) => _current = Token(env);

    private static string Token(IWebHostEnvironment? env)
    {
        var version = typeof(AssetVersion).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? "0";

        // FNV-1a 32-bit — a stable, non-cryptographic token (cache-busting only, not security).
        uint hash = FnvOffset;
        Fold(ref hash, Encoding.UTF8.GetBytes(version));

        if (env is not null && !string.IsNullOrEmpty(env.WebRootPath))
        {
            foreach (var relative in VersionedAssets)
            {
                var path = Path.Combine(env.WebRootPath, relative);
                if (File.Exists(path))
                    Fold(ref hash, File.ReadAllBytes(path));
            }
        }

        return hash.ToString("x8");
    }

    private static void Fold(ref uint hash, byte[] data)
    {
        foreach (var b in data)
        {
            hash ^= b;
            hash *= FnvPrime;
        }
    }
}
