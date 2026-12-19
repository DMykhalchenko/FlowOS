using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// The crest icon container (.s-crest) is the promoted shell icon ring (icon-system-spec
// §Container shapes, component-canon §8, TRC-ICON-ADAPTER-001). It is a cross-component
// shell motif, so it has a single source in app.css and must never be re-declared in a
// scoped .razor.css — a duplicate would silently diverge from the canon ring (#1785).
public sealed class CrestSingleSourceGuardTests
{
    private static readonly string WebRoot =
        Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");

    private static readonly Regex CrestRule =
        new(@"\.s-crest\b[^{}]*\{", RegexOptions.Compiled);

    private static readonly Regex CssComment =
        new(@"/\*.*?\*/", RegexOptions.Compiled | RegexOptions.Singleline);

    // A comment that names `.s-crest` is prose, not a selector — and without this the rule's `[^{}]*` runs
    // straight through the comment into the next real rule's brace (flowos-ops#2073).
    private static int CrestRuleCount(string css) => CrestRule.Matches(CssComment.Replace(css, " ")).Count;

    [Fact]
    public void SCrest_IsDeclaredExactlyOnce_InAppCss()
    {
        var appCss = Path.Combine(WebRoot, "..", "FlowOS.Web.UI", "wwwroot", "css", "app.css");
        var count = CrestRuleCount(File.ReadAllText(appCss));

        Assert.True(
            count == 1,
            $".s-crest must be declared exactly once in app.css (found {count}). It is the single "
            + "source for the crest icon container (icon-system-spec §Container shapes).");
    }

    [Fact]
    public void SCrest_IsNotRedeclared_InScopedRazorCss()
    {
        var offenders = Directory
            .EnumerateFiles(WebRoot, "*.razor.css", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => CrestRuleCount(File.ReadAllText(f)) > 0)
            .Select(Path.GetFileName)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            ".s-crest must not be re-declared in a scoped .razor.css (single source is app.css). "
            + $"Offenders: {string.Join(", ", offenders)}");
    }

    [Fact]
    public void ACommentThatNamesSCrest_IsNotARedeclaration()
    {
        const string css = "/* icon centred via `.s-crest`, `wwwroot/css/app.css` */\n.flow-hact { color: red; }";

        Assert.Equal(0, CrestRuleCount(css));
    }

    [Fact]
    public void ARealSCrestRule_IsStillFound_EvenNextToAComment()
    {
        const string css = "/* the ring */\n.s-crest { width: 2rem; }";

        Assert.Equal(1, CrestRuleCount(css));
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;
            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
