using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Architecture.Web;

// D41-C1, D41-K-C1 (#7616) — «forced-colors: the ring and the borders are visible». A text field's focus indicator is a line whose
// colour the system replaces, so the field would show no focus at all; app.css carries the one rule that gives it the system outline.
// This guard keeps that rule from being deleted as «a media query nobody can see» — the failure the canon recorded as K-C1
// («there is no forced-colors rule today»).
public sealed class ForcedColorsGuardTests
{
    [Fact]
    public void AppCss_GivesAFieldInFocusTheSystemOutline_UnderForcedColors()
    {
        var css = Regex.Replace(File.ReadAllText(Path.Combine(RepoRoot(), "src/Web/FlowOS.Web.UI/wwwroot/css/app.css")), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        var block = Regex.Match(css, @"@media \(forced-colors: active\)\s*\{(?<body>.*?)\n\}", RegexOptions.Singleline);
        Assert.True(block.Success, "app.css has no @media (forced-colors: active) block.");

        var body = block.Groups["body"].Value;
        foreach (var field in new[] { "input:focus-visible", "textarea:focus-visible", "select:focus-visible" })
            Assert.Contains(field, body);
        Assert.Matches(@"outline:\s*2px solid Highlight\s*!important", body);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
