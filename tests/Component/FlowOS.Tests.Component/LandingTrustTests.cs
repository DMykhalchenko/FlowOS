using FlowOS.Web.Components.Shared;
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
        Assert.Equal("/pricing", cut.Find(".ltr-close a.lp-btn-ghost").GetAttribute("href"));
        Assert.Contains("intent=teach", cut.Find(".ltr-close a.lp-btn-fill").GetAttribute("href"));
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
}
