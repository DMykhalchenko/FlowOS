// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #8859 (comparison of «Актуальне» on staging, #8226; boards Main, DeskActual) — a class row is a FLAT 52px row: it takes a plate
// (the hover and the press) only when it is touched, and on the wide feed it has the hall column. On staging the rest state was a
// 56px plate with a 12px radius, and the hall column did not exist at all, so the board's «Камерний зал» had nothing to draw it.
// CSS-source guards: the measurement is live at 390 and 1440 px; this stops the old rule coming back.
public sealed class ClassRowBoardCssGuardTests
{
    [Fact]
    public void TheRowAtRest_IsFlat_52px_NoRadius_AndKeepsItsLine()
    {
        var css = ReadCss("src", "Web", "FlowOS.Web", "Components", "Shared", "FlowClassRow.razor.css");

        var row = Rule(css, @"\n\.cr\s*\{");
        Assert.Contains("min-height: 52px", row);
        Assert.DoesNotContain("border-radius", row);
        Assert.Contains("border-bottom: 1px solid color-mix(in srgb, var(--sumi) 13%, transparent)", row);
    }

    [Fact]
    public void ThePlate_IsOnlyTheHoverAndThePress()
    {
        var css = ReadCss("src", "Web", "FlowOS.Web", "Components", "Shared", "FlowClassRow.razor.css");

        Assert.Contains("border-radius: 12px", Rule(css, @"\.cr--clickable:hover\s*\{"));
        Assert.Contains("border-radius: 12px", Rule(css, @"\.cr--clickable:active\s*\{"));
    }

    [Fact]
    public void TheHallCell_IsHiddenInTheRow_AndDrawnOnlyByTheWideFeed()
    {
        var row = ReadCss("src", "Web", "FlowOS.Web", "Components", "Shared", "FlowClassRow.razor.css");
        var feed = ReadCss("src", "Web", "FlowOS.Web", "Components", "Pages", "Student", "FeedPage.razor.css");

        Assert.Contains("display: none", Rule(row, @"\.cr-h\s*\{"));
        Assert.Contains("display: block", Rule(feed, @"\.fd\s+::deep\s+\.cr-h\s*\{"));
        Assert.Contains("grid-template-columns: auto 1fr 160px auto", Rule(feed, @"\.fd\s+::deep\s+\.cr\s*\{"));
    }

    private static string Rule(string css, string selectorPattern)
    {
        var m = Regex.Match(css, selectorPattern + @"(?<body>[^}]*)\}");
        Assert.True(m.Success, $"CSS rule '{selectorPattern}' not found");
        return m.Groups["body"].Value;
    }

    private static string ReadCss(params string[] path)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        return Regex.Replace(File.ReadAllText(Path.Combine([dir!, .. path])), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
    }
}
