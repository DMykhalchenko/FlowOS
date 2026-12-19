// SPDX-License-Identifier: Apache-2.0
using System.Linq;
using System.Reflection;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;

namespace FlowOS.Web;

// Cache-busting / cache-invalidation token for every hand-linked static asset the app-shell service
// worker (service-worker.js) is allowed to cache — css/**, js/**, icons/**, fonts/**, plus a short
// list of top-level files (manifest, favicons, the scoped-style bundle, the worker script itself).
// Unlike the /_framework/ import, these are linked by a plain path, so browsers (and the Cloudflare
// edge) heuristically cache them and a CSS/JS change ships stale to returning users until a hard
// reload (#1137). Appending ?v=Current busts that cache; the same token is CACHE_NAME's suffix in
// service-worker.js, so a change also evicts the worker's own Cache Storage entry.
//
// #4752 — VersionedAssets/VersionedDirectories below are enumerated to mirror service-worker.js's
// STATIC_PREFIXES/STATIC_EXACT exactly (minus /_framework/, deliberately excluded from both — see
// that file), rather than a hand-typed file list. The previous fixed ten-file list was exactly the
// bug: eight of the files service-worker.js actually caches (js/circuit-reconnect.js,
// js/consent.js, js/dialog.js, js/gtm-loader.js, js/attribution.js, js/crop-geometry.js,
// js/install-prompt.js, js/geo-suggest.js, js/landing-reveal.js, plus every icon/font) were never in
// it, so a fix to any of them never bumped CACHE_NAME and never reached a returning visitor. A list
// that must be kept in sync by hand is what drifted; enumerating the directories the worker actually
// serves from cannot drift the same way — a new file under one of them is covered the moment it
// exists, with no second edit required.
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

    // Top-level files, relative to the web root — mirrors service-worker.js's STATIC_EXACT plus the
    // worker script and the scoped-style bundle (editing any scoped component CSS lands in
    // FlowOS.Web.styles.css, so hashing that bundle covers every scoped-style change in one file).
    private static readonly string[] VersionedFiles =
    [
        "FlowOS.Web.styles.css",
        "manifest.webmanifest",
        "service-worker.js",
        "offline.html",
        "favicon.ico",
        "favicon-16.png",
        "favicon-32.png",
        "apple-touch-icon.png",
    ];

    // Directories, relative to the web root, whose files service-worker.js caches by prefix
    // (STATIC_PREFIXES) — every file under each is folded into the token, recursively.
    private static readonly string[] VersionedDirectories = ["css", "js", "icons", "fonts"];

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

        if (env is not null)
        {
            foreach (var relative in EnumerateVersionedAssets(env.WebRootFileProvider))
            {
                var file = env.WebRootFileProvider.GetFileInfo(relative);
                if (!file.Exists)
                    continue;

                using var stream = file.CreateReadStream();
                using var buffer = new MemoryStream();
                stream.CopyTo(buffer);
                Fold(ref hash, buffer.ToArray());
            }
        }

        return hash.ToString("x8");
    }

    // Read through the web root's file provider, not WebRootPath: the stylesheets are static assets of FlowOS.Web.UI (#11830), which an unpublished host serves from the library's own folder through
    // the static-web-assets manifest, so a hash of the host's wwwroot alone would not move when app.css does.
    // Sorted for a deterministic fold order: enumeration order is not guaranteed, and the token must be stable across two boots that see the same bytes (Token_IsStable_WhenAssetsAreUnchanged).
    private static IEnumerable<string> EnumerateVersionedAssets(IFileProvider provider)
    {
        foreach (var file in VersionedFiles)
            yield return file;

        foreach (var directory in VersionedDirectories)
        {
            foreach (var path in EnumerateFiles(provider, directory).OrderBy(p => p, StringComparer.Ordinal))
                yield return path;
        }
    }

    private static IEnumerable<string> EnumerateFiles(IFileProvider provider, string directory)
    {
        foreach (var entry in provider.GetDirectoryContents(directory))
        {
            var path = directory + "/" + entry.Name;
            if (entry.IsDirectory)
            {
                foreach (var nested in EnumerateFiles(provider, path))
                    yield return nested;
            }
            else
            {
                yield return path;
            }
        }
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
