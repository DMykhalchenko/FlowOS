using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #1970 — the feed group-bar ring must sit FLUSH under the app header. The old pattern gave .me-shell a
// top padding and cancelled it with a .fr negative margin; that cancel broke when #2004 nested the ring
// inside FlowMasterDetail, re-opening a header↔ring gap. Guard that neither the padding nor the fragile
// cancel-margin comes back.
public sealed class FeedRingFlushTests
{
    [Fact]
    public void MeShell_HasNoTopPadding()
    {
        // padding shorthand must start at 0 (top) — a non-zero top re-opens the header gap.
        var padding = Declaration(Rule(@"\.me-shell(?!\s*::deep)"), "padding");
        Assert.StartsWith("0 ", padding);
    }

    [Fact]
    public void FeedRing_HasNoNegativeTopMargin()
    {
        var body = Rule(@"\.me-shell ::deep \.fgb");
        Assert.DoesNotContain("margin", body);   // no cancel-margin at all — flush comes from zero shell padding
    }

    private static string Declaration(string ruleBody, string property)
    {
        var m = Regex.Match(ruleBody, property + @"\s*:\s*(?<v>[^;]+);");
        Assert.True(m.Success, $"'{property}' not found in rule");
        return m.Groups["v"].Value.Trim();
    }

    private static string Rule(string selectorPattern)
    {
        var m = Regex.Match(ReadCss(), selectorPattern + @"\s*\{(?<body>[^}]*)\}");
        Assert.True(m.Success, $"CSS rule '{selectorPattern}' not found in FeedPage.razor.css");
        return m.Groups["body"].Value;
    }

    private static string ReadCss()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!,
            "src", "Web", "FlowOS.Web", "Components", "Pages", "Student", "FeedPage.razor.css"));
    }
}
