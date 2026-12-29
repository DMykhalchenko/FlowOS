using FlowOS.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #7688 layer 2/4 — board LandingTrust. Every plate is a claim the product answers for, so the case worth
// guarding is the readiness mark: exactly the two plates the board draws as «незабаром» carry it.
public sealed class LandingTrustTests : FlowOSTestContext
{
    [Fact]
    public void DrawsFourUkrainePlatesAndThreeConsciencePlates_AndTheClosingPair()
    {
        var cut = Render<LandingTrust>();

        Assert.Equal(4, cut.FindAll(".ltr-grid--4 .ltr-plate").Count);
        Assert.Equal(3, cut.FindAll(".ltr-grid--3 .ltr-plate").Count);
        Assert.Equal("/pricing", cut.Find(".ltr-keys--phone a.lp-btn-ghost").GetAttribute("href"));
        Assert.Contains("intent=teach", cut.Find(".ltr-keys--phone a.lp-btn-fill").GetAttribute("href"));
    }

    [Fact]
    public void OnlyTheAlertAndPowerPlates_AreMarkedComingSoon()
    {
        var cut = Render<LandingTrust>();

        var marked = cut.FindAll(".ltr-plate")
            .Where(p => p.QuerySelector(".ltr-soon") is not null)
            .Select(p => p.QuerySelector(".ltr-name")!.TextContent)
            .ToList();

        Assert.Equal(["During an air alert", "Without power"], marked);
    }

    // #10635 (owner 17.11): the word goes with the prod flag of its function — each plate stops saying «Незабаром» when ITS flag is on, and only then.
    [Fact]
    public void EachSoonMark_GoesWithTheFlagOfItsOwnFunction()
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.IntegrationsAirAlarmSource));

        var cut = Render<LandingTrust>();

        var marked = cut.FindAll(".ltr-plate")
            .Where(p => p.QuerySelector(".ltr-soon") is not null)
            .Select(p => p.QuerySelector(".ltr-name")!.TextContent)
            .ToList();

        Assert.Equal(["Without power"], marked);
    }

    [Fact]
    public void WithBothFlagsOn_NoPlateSaysComingSoon()
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OnlyReleaseFlagGate(
            FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.IntegrationsAirAlarmSource,
            FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.IntegrationsPowerSchedule));

        var cut = Render<LandingTrust>();

        Assert.Empty(cut.FindAll(".ltr-soon"));
    }

    // #8569 (owner 2026-10-26) — Tab follows what is drawn. The boards draw the closing keys in opposite orders (LandingPhoneTrust: the main
    // key over «Ціни»; LandingTrust: «Ціни» left of the main key), so there are two sets, each in its own board's order; the CSS draws one and
    // `display: none`s the other, which keeps it out of the tab order and the accessibility tree. No `column-reverse` anywhere.
    [Fact]
    public void ClosingKeys_AreTwoSets_EachInTheOrderItsBoardDraws()
    {
        var cut = Render<LandingTrust>();

        var phone = cut.FindAll(".ltr-keys--phone a").Select(a => a.GetAttribute("href")).ToList();
        var desktop = cut.FindAll(".ltr-keys--desktop a").Select(a => a.GetAttribute("href")).ToList();

        Assert.Equal(2, phone.Count);
        Assert.Equal("/pricing", phone[1]);
        Assert.Contains("intent=teach", phone[0]);
        Assert.Equal(["/pricing", phone[0]], desktop);
    }

    [Fact]
    public void ClosingKeys_OneSetIsDrawnPerWidth_AndNothingIsReversed()
    {
        var css = File.ReadAllText(FindRepoFile("src", "Web", "FlowOS.Web", "Components", "Shared", "LandingTrust.razor.css"));
        var desktopOnly = css[css.IndexOf("@media (min-width: 1024px)", StringComparison.Ordinal)..];
        var phoneOnly = css[..css.IndexOf("@media (min-width: 1024px)", StringComparison.Ordinal)];

        Assert.DoesNotContain("column-reverse", css);
        Assert.DoesNotContain("row-reverse", css);
        Assert.Matches(@"\.ltr-keys--desktop\s*\{\s*display:\s*none;", phoneOnly);
        Assert.Matches(@"\.ltr-keys--phone\s*\{\s*display:\s*none;", desktopOnly);
        Assert.Matches(@"\.ltr-keys--desktop\s*\{\s*display:\s*flex;", desktopOnly);
    }

    // The card is the boards' own values, not the nearest tokens (owner 2026-10-26): the light ones are new tokens, the dark ones derived.
    [Fact]
    public void ClosingCard_UsesTheBoardTokens()
    {
        var css = File.ReadAllText(FindRepoFile("src", "Web", "FlowOS.Web", "Components", "Shared", "LandingTrust.razor.css"));
        var theme = File.ReadAllText(FindRepoFile("src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "radzen-theme.css"));

        Assert.Contains("background: var(--lp-close-card);", css);
        Assert.Contains("border: 1px solid var(--lp-close-line);", css);
        Assert.Contains("--lp-close-card:    #f4eee4;", theme);
        Assert.Contains("--lp-close-line:    rgba(42,38,32,.12);", theme);
        Assert.Contains("--lp-close-card:    var(--sheet-top);", theme);
        Assert.Contains("--lp-close-line:    var(--line-1);", theme);
    }

    // #13754 (owner 2026-12-29) — the closing card stood on the footer's line from 1024 px: the section ended with no space below.
    [Fact]
    public void TheSection_KeepsSpaceBeforeTheFooter_AtBothWidths()
    {
        var css = File.ReadAllText(FindRepoFile("src", "Web", "FlowOS.Web", "Components", "Shared", "LandingTrust.razor.css"));
        var desktop = css.IndexOf("@media (min-width: 1024px)", StringComparison.Ordinal);

        Assert.Matches(@"\.ltr\s*\{\s*padding:\s*12px 0 28px;", css[..desktop]);
        Assert.Matches(@"\.ltr\s*\{\s*padding:\s*40px 0;", css[desktop..]);
    }

    private static string FindRepoFile(params string[] segments)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine([dir.FullName, .. segments]);
            if (File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }

        throw new FileNotFoundException(string.Join('/', segments));
    }
}
