using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #2887 — a two-up row (.flow-field-two) that pairs DATETIME fields clipped both values at 390px, because
// FlowFieldRow.razor.css's top comment CLAIMED it "collapses to a single column on narrow screens" but no
// media query ever implemented it. The fix stacks a datetime two-up below the sm breakpoint, keyed off the
// row's own content (:has(.dtf)) — never a prop (the FlowFieldRow spec is emphatic it is "not a layout
// primitive"). This guard reads the CSS source so the collapse cannot be silently dropped again — and so a
// future author cannot "fix" it back into a prop.
public sealed class FlowFieldRowCssGuardTests
{
    [Fact]
    public void DatetimeTwoUp_CollapsesToOneColumn_BelowTheMobileBreakpoint()
    {
        var css = ReadCss();

        // A narrow-screen media query must exist and stack .flow-field-two:has(.dtf) to a single column.
        var media = Regex.Match(css, @"@media[^{]*max-width:\s*\d+px[^{]*\{(?<body>.*?)\n\}", RegexOptions.Singleline);
        Assert.True(media.Success, "FlowFieldRow.razor.css has no narrow-screen @media(max-width) block — the datetime two-up collapse (#2887) is gone.");

        var body = media.Groups["body"].Value;
        Assert.Matches(@"\.flow-field-two:has\(\.dtf\)\s*\{[^}]*flex-direction:\s*column", body.Replace("\n", " "));
    }

    [Fact]
    public void Collapse_IsContentKeyed_NotAProp()
    {
        // The collapse must key off :has(.dtf), never a class the caller opts into — FlowFieldRow is "not a
        // layout primitive" and has no responsive props (its spec). Guard against a --stack modifier creeping in.
        var css = ReadCss();
        Assert.Contains(".flow-field-two:has(.dtf)", css);
    }

    private static string ReadCss()
    {
        var path = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web.UI",
            "Components", "Shared", "FlowFieldRow.razor.css");
        Assert.True(File.Exists(path), $"FlowFieldRow.razor.css not found at {path}");
        return File.ReadAllText(path);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }
}
