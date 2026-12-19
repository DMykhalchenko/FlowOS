// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Tests.Architecture.Web;

// net11 1.6 (#11830): the shared stylesheets (wwwroot/css) moved from the host to the Razor class library FlowOS.Web.UI, and the scoped CSS of each area follows its components in 1.7. A guard
// that reads «every stylesheet of the Web» therefore reads two roots, and a path in its baseline stays relative to the root the file lives in (`wwwroot/css/app.css`, `Components/…`), so a
// move between the two roots changes no key.
internal static class WebCss
{
    public static IReadOnlyList<string> Roots(string webRoot) =>
        [webRoot, Path.GetFullPath(Path.Combine(webRoot, "..", "FlowOS.Web.UI"))];

    public static IEnumerable<string> Enumerate(string webRoot, string pattern, SearchOption option) =>
        Roots(webRoot).Where(Directory.Exists).SelectMany(root => Directory.EnumerateFiles(root, pattern, option));

    public static string Relative(string webRoot, string file)
    {
        var root = Roots(webRoot).First(r => file.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.Ordinal));
        return Path.GetRelativePath(root, file);
    }
}
