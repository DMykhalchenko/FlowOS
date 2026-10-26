using System.Globalization;
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// Owner 2026-10-26 — the separated switcher reads «UA · EN», as the boards write it (LandingHero, LandingPhoneMenu), not «EN | UA». The order
// and the separator are the component's, so every surface that shows both languages changes together; this pins them in one place.
public sealed class FlowLanguageSwitcherOrderTests : FlowOSTestContext
{
    [Theory]
    [InlineData("uk")]
    [InlineData("en")]
    public void TheSeparatedSwitcher_ReadsUkrainianFirst_WithADotBetween_InEitherActiveLanguage(string active)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(active);

            var cut = Render<FlowLanguageSwitcher>(p => p.Add(x => x.Separated, true));

            Assert.Equal(["UA", "EN"], cut.FindAll("button.flow-lang-opt").Select(b => b.TextContent.Trim()).ToArray());
            Assert.Equal(["uk", "en"], cut.FindAll("button.flow-lang-opt").Select(b => b.GetAttribute("value")!).ToArray());
            Assert.Equal("·", Assert.Single(cut.FindAll(".flow-lang-sep")).TextContent);
            // Which one is active is still marked, and only that one is disabled — the positive half that makes the order above mean something.
            var on = Assert.Single(cut.FindAll("button.flow-lang-opt[aria-current='true']"));
            Assert.Equal(active, on.GetAttribute("value"));
            Assert.True(on.HasAttribute("disabled"));
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Fact]
    public void TheCycleBadge_IsNotAffected_ItStillShowsOnlyTheActiveLanguage()
    {
        var cut = Render<FlowLanguageSwitcher>();

        Assert.Empty(cut.FindAll("button.flow-lang-opt"));
        Assert.Single(cut.FindAll("button.flow-lang-cycle"));
    }
}
