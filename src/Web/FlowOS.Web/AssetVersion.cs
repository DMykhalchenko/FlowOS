using System.Reflection;
using System.Text;

namespace FlowOS.Web;

// Cache-busting token for hand-linked static assets (css/app.css, css/radzen-theme.css, js/theme.js).
// Unlike the framework-fingerprinted scoped bundle (FlowOS.Web.styles.css), these are linked by a
// plain path, so browsers heuristically cache them and a CSS/JS change ships stale to returning users
// until a hard-reload (#1137). Appending ?v=Current — which changes per build — busts that cache.
internal static class AssetVersion
{
    public static string Current { get; } = Compute();

    private static string Compute()
    {
        var version = typeof(AssetVersion).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? "0";

        // FNV-1a 32-bit — a stable, non-cryptographic token (cache-busting only, not security).
        uint hash = 2166136261;
        foreach (var b in Encoding.UTF8.GetBytes(version))
        {
            hash ^= b;
            hash *= 16777619;
        }

        return hash.ToString("x8");
    }
}
