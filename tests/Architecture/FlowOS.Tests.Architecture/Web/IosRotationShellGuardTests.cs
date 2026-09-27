using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #6391 — rotating the installed iOS PWA broke the layout and rotating back did not restore it.
// There is no WebKit on any agent host, so the rotation itself is verified on a device; what can be
// held here is the three rules that fix owns, each of which is one silent deletion away from the bug:
// no text-size-adjust lets WebKit inflate text on landscape; no viewport-fit=cover zeroes every
// env(safe-area-inset-*) the docks are written against; and cover WITHOUT the side insets puts
// landscape content under the notch.
public sealed class IosRotationShellGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static string Read(string relative) => File.ReadAllText(Path.Combine(RepoRoot, relative));

    private static string AppCss() => Read("src/Web/FlowOS.Web/wwwroot/css/app.css");

    [Fact]
    public void ViewportMeta_DeclaresViewportFitCover()
    {
        var app = Read("src/Web/FlowOS.Web/Components/App.razor");
        var meta = Regex.Match(app, "<meta name=\"viewport\" content=\"(?<content>[^\"]*)\"");

        Assert.True(meta.Success, "No viewport meta in App.razor");
        Assert.Contains("viewport-fit=cover", meta.Groups["content"].Value);
    }

    [Theory]
    [InlineData("-webkit-text-size-adjust")]
    [InlineData("text-size-adjust")]
    public void Html_PinsTextSizeAdjustTo100Percent(string property)
    {
        var body = RuleBody(AppCss(), "html");

        Assert.Matches(@"(^|[;\s])" + Regex.Escape(property) + @":\s*100%", body);
    }

    [Theory]
    [InlineData("body")]
    [InlineData(".flow-shell")]
    public void SideSafeAreaInsets_ArePaid(string selector)
    {
        var bodies = RuleBodies(AppCss(), selector);

        Assert.Contains(bodies, b =>
            b.Contains("env(safe-area-inset-left") && b.Contains("env(safe-area-inset-right"));
    }

    private static string RuleBody(string css, string selector) =>
        Assert.Single(RuleBodies(css, selector).Where(b => b.Contains("text-size-adjust")));

    // Rules whose selector is exactly `selector` (not a grouped `html, body` nor a descendant rule),
    // matched at line start so `.lp-root body` or `body:has(...)` never count.
    private static IReadOnlyList<string> RuleBodies(string css, string selector) =>
        Regex.Matches(css, @"(?m)^" + Regex.Escape(selector) + @"\s*\{(?<body>[^}]*)\}")
            .Select(m => m.Groups["body"].Value)
            .ToList();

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
