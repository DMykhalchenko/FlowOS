// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #13725 — what the boards of a space's public pages draw and bUnit cannot see: each rule was missing on a live space.
public sealed class SpacePublicBoardCssGuardTests
{
    [Theory]
    [InlineData(".pub-cta")]
    [InlineData(".pub-content-closing-key")]
    public void TheGreenKeysOfAnArticle_WearTheSharedPairOfFillAndInk(string selector)
    {
        var rule = Rule(Read("FlowOS.Web.UI", "Components", "Pages", "Public", "ContentPageView.razor.css"), selector);

        Assert.Contains("background: var(--cta-fill)", rule);
        Assert.Contains("color: var(--cta-ink)", rule);
    }

    [Fact]
    public void TheQuietLinksUnderTheSchedule_ShareOneRowUnderAThinLine_AndWrap()   // D52-K35
    {
        var css = Read("FlowOS.Web.UI", "Components", "Shared", "CatalogueMoreLine.razor.css");

        Assert.Matches(@"display: flex;\s*flex-wrap: wrap;\s*column-gap: 24px", Rule(css, ".cml-quiet"));
        Assert.Contains("border-top: 1px solid var(--line-soft)", Rule(css, ".cml-quiet"));
        Assert.Contains("min-height: 44px", Rule(css, ".cml-quiet ::deep a"));
        Assert.Contains("min-height: 44px", Rule(css, ".cml-seek"));
    }

    [Fact]
    public void TheMonthKeyAndTheMapLink_AnswerThePointer()   // D41-S2: an outlined key gets a ground, a link its line
    {
        var css = Read("FlowOS.Web.UI", "Components", "Shared", "CatalogueMoreLine.razor.css");

        Assert.Contains("var(--state-hover)", Rule(css, ".cml-month:hover"));
        Assert.Contains("var(--state-press)", Rule(css, ".cml-month:active"));
        Assert.Contains("underline", Rule(Read("FlowOS.Web", "Components", "Pages", "Public", "StudioClassesPage.razor.css"), ".cls-map-foot a:hover"));
    }

    [Fact]
    public void TheConsentLinksOfTheRequestForm_AreUnderlined()
        => Assert.Contains("text-decoration: underline", Rule(Read("FlowOS.Web", "Components", "Pages", "Public", "SeekFormPage.razor.css"), ".skf-consent ::deep a"));

    [Fact]
    public void TheDeskSchedule_DropsTheSeatsByItsOwnWidth_NotByTheScreen()
    {
        var css = Read("FlowOS.Web.UI", "Components", "Pages", "Public", "StudioDeskSchedule.razor.css");

        Assert.Contains("container: desk-schedule / inline-size", Rule(css, ".shd"));
        Assert.Matches(@"@container desk-schedule \(max-width: 560px\)[\s\S]*?\.shd-seats\s*\{\s*display:\s*none", css);
    }

    private static string Rule(string css, string selector)
    {
        var match = Regex.Match(css, $@"(?m)^\s*{Regex.Escape(selector)}\s*\{{(?<body>[^}}]*)\}}");
        Assert.True(match.Success, $"no rule {selector}");
        return match.Groups["body"].Value;
    }

    private static string Read(params string[] path)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return File.ReadAllText(Path.Combine([dir!.FullName, "src", "Web", .. path]));
    }
}
