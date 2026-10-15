using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Architecture.Web;

// D47-S1, DEC-350 (#7660) — the scrollbar is declared ONCE, in app.css, on the tokens. A component stylesheet that writes its
// own `scrollbar-color`, or a `scrollbar-width` other than the opt-out `none`, is a second declaration that will drift from the
// first (the state #3355 found: four hand-copied blocks and the raw browser bar everywhere else).
public sealed class ScrollbarDeclarationGuardTests
{
    private static readonly Regex Comments = new(@"/\*.*?\*/", RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex Color = new(@"scrollbar-color\s*:", RegexOptions.Compiled);
    private static readonly Regex Width = new(@"scrollbar-width\s*:\s*(?<v>[a-z]+)", RegexOptions.Compiled);

    [Fact]
    public void NoStylesheetButAppCss_DeclaresScrollbarColor_OrAScrollbarWidthOtherThanNone()
    {
        var root = RepoRoot();
        var offenders = new List<string>();

        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src", "Web", "FlowOS.Web"), "*.css", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative.Contains("/obj/") || relative.Contains("/bin/") || relative.Contains("/lib/") || relative.EndsWith("wwwroot/css/app.css", StringComparison.Ordinal))
                continue;

            var css = Comments.Replace(File.ReadAllText(file), string.Empty);
            if (Color.IsMatch(css))
                offenders.Add($"{relative}: scrollbar-color");
            foreach (Match m in Width.Matches(css))
                if (m.Groups["v"].Value != "none")
                    offenders.Add($"{relative}: scrollbar-width: {m.Groups["v"].Value}");
        }

        Assert.True(offenders.Count == 0,
            "The scrollbar is declared once, in app.css, on --scroll-thumb / --scroll-thumb-hover / --scroll-track (D47-S1). Remove:\n"
            + string.Join('\n', offenders));
    }

    [Fact]
    public void TheScrollbarTokens_AreDeclaredInBothThemes()
    {
        var css = Comments.Replace(File.ReadAllText(Path.Combine(RepoRoot(), "src/Web/FlowOS.Web/wwwroot/css/radzen-theme.css")), string.Empty);

        foreach (var token in new[] { "--scroll-thumb:", "--scroll-thumb-hover:", "--scroll-track:" })
            Assert.True(Regex.Matches(css, Regex.Escape(token)).Count == 2, $"{token} must be declared once per theme (light and dark).");
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
