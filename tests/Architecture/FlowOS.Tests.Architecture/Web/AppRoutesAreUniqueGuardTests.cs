// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Architecture.Web;

// #13938 — the app's router reads the pages of the app and of the UI library together. One address in both stops the app at start, for everyone, and neither the build nor a test of the web says so:
// a page the app draws in its own way keeps its web twin in the host (src/Web/FlowOS.Web), and only the view they share in the library.
public sealed partial class AppRoutesAreUniqueGuardTests
{
    private static readonly string[] s_roots = ["src/App/FlowOS.App", "src/Web/FlowOS.Web.UI"];

    [Fact]
    public void NoAddress_IsDeclaredTwice()
    {
        var pages = Pages();

        Assert.All(s_roots, root => Assert.Contains(pages, p => p.File.StartsWith(root, StringComparison.Ordinal)));
        Assert.Empty(Repeated(pages));
    }

    [Theory]
    [InlineData("/me/teachers", "/me/teachers", true)]
    [InlineData("/me/teachers", "/Me/Teachers/", true)]
    [InlineData("/me/c/{Id:guid}", "/me/c/{Other:guid}", true)]
    [InlineData("/me/c/{Id:guid}", "/me/c/new", false)]
    [InlineData("/me/c/{Id:guid}", "/me/c/{Id}", false)]
    public void TheSameAddress_IsSeenUnderAnotherSpelling(string one, string other, bool same) =>
        Assert.Equal(same, Repeated([("a", one), ("b", other)]).Count == 1);

    private static List<(string File, string Route)> Pages() =>
        [.. from root in s_roots
            from file in Directory.EnumerateFiles(Path.Combine(RepoRoot(), root), "*.razor", SearchOption.AllDirectories)
            where !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
            from Match page in PageDirective().Matches(File.ReadAllText(file))
            select (Path.GetRelativePath(RepoRoot(), file).Replace('\\', '/'), page.Groups[1].Value)];

    private static List<string> Repeated(IEnumerable<(string File, string Route)> pages) =>
        [.. pages.GroupBy(p => Parameter().Replace(p.Route.Trim('/'), "{$1}").ToLowerInvariant())
            .Where(g => g.Count() > 1)
            .Select(g => $"/{g.Key}: {string.Join(", ", g.Select(p => p.File))}")];

    // A name of a parameter does not tell two addresses apart; its constraint does.
    [GeneratedRegex(@"\{\*{0,2}\w+(:[^}]+|\?)?\}")]
    private static partial Regex Parameter();

    [GeneratedRegex("^@page \"([^\"]+)\"", RegexOptions.Multiline)]
    private static partial Regex PageDirective();

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
