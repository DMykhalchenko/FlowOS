// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Tests.Architecture.Web;

// net11 epic 1 (#11830, ADR-0033): the UI is moving from the host (src/Web/FlowOS.Web) to the Razor class library (src/Web/FlowOS.Web.UI), first the shared stylesheets, then components area by area (1.7).
// A guard that reads «every component» or «every stylesheet» of the Web therefore reads both projects, and a path it reports stays relative to the root its file lives in (`Components/…`,
// `wwwroot/css/app.css`), so a file moving between the two changes no key and drops out of no guard.
internal static class WebSources
{
    private const string Host = "FlowOS.Web";

    public static IReadOnlyList<string> Roots(string dir)
    {
        var full = Path.GetFullPath(dir);
        var marker = Path.DirectorySeparatorChar + "src" + Path.DirectorySeparatorChar + "Web" + Path.DirectorySeparatorChar + Host;
        var at = full.IndexOf(marker, StringComparison.Ordinal);
        var end = at + marker.Length;
        if (at < 0 || (end < full.Length && full[end] != Path.DirectorySeparatorChar))
            return [full];

        return [full, full[..(at + marker.Length)] + ".UI" + full[end..]];
    }

    public static IEnumerable<string> Enumerate(string dir, string pattern, SearchOption option = SearchOption.TopDirectoryOnly) =>
        Roots(dir).Where(Directory.Exists).SelectMany(root => Directory.EnumerateFiles(root, pattern, option));

    // A path a guard spells under the host, for a file that has since moved to the library (#11831).
    public static string Resolve(string path) =>
        System.IO.File.Exists(path) ? path : Roots(Path.GetDirectoryName(Path.GetFullPath(path))!).Select(root => Path.Combine(root, Path.GetFileName(path))).FirstOrDefault(System.IO.File.Exists) ?? path;

    public static string Relative(string dir, string file)
    {
        var root = Roots(dir).First(r => file.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.Ordinal));
        return Path.GetRelativePath(root, file);
    }
}
