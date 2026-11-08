// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Shared.Settings;
using Xunit;

namespace FlowOS.Tests.Component;

// #7444, DEC-259 / D52-P4 (boards SpacePage, SpacePageBad): the preview of the «Записатися» key and the accent that paints it.
public sealed class SpaceAccentBlockTests : FlowOSTestContext
{
    private readonly List<string> _picked = [];

    private IRenderedComponent<SpaceAccentBlock> Render(string? accent = null) =>
        Render<SpaceAccentBlock>(p => p
            .Add(c => c.Name, "Простір Дихання")
            .Add(c => c.Locality, "Поділ, Київ")
            .Add(c => c.AccentHex, accent)
            .Add(c => c.OnPick, (string hex) => _picked.Add(hex)));

    [Fact]
    public void NotChosen_ShowsTheDefaultOlive_WithItsRatioAndAA()
    {
        var cut = Render();

        Assert.Equal("true", cut.Find("[data-testid='sab-sw-olive']").GetAttribute("aria-checked"));
        Assert.Equal("4.8 · AA", cut.Find("[data-testid='sab-ratio']").TextContent.Trim());
        Assert.Equal("#58733a", cut.Find("[data-testid='sab-key'] rect").GetAttribute("fill"));
        Assert.Contains("sab-key--light-ink", cut.Find("[data-testid='sab-key']").ClassName);
        Assert.Empty(cut.FindAll("[data-testid='sab-why']"));
    }

    [Fact]
    public void TheSwatches_AreSixRadios_NamedByTheirColour()
    {
        var cut = Render();

        var radios = cut.FindAll("[role='radio']");
        Assert.Equal(6, radios.Count);
        Assert.Single(radios, r => r.GetAttribute("aria-checked") == "true");
        Assert.All(radios, r => Assert.False(string.IsNullOrWhiteSpace(r.GetAttribute("aria-label"))));
        Assert.Equal("radiogroup", cut.Find(".sab-swatches").GetAttribute("role"));
    }

    [Fact]
    public void PickingAReadyColour_RaisesIt_AndThePreviewFollowsAtOnce()
    {
        var cut = Render();

        cut.Find("[data-testid='sab-sw-teal']").Click();

        Assert.Equal(["#2f6f6a"], _picked);
        Assert.Equal("#2f6f6a", cut.Find("[data-testid='sab-key'] rect").GetAttribute("fill"));
        Assert.Equal("true", cut.Find("[data-testid='sab-sw-teal']").GetAttribute("aria-checked"));
        Assert.Equal("false", cut.Find("[data-testid='sab-sw-olive']").GetAttribute("aria-checked"));
    }

    [Fact]
    public void EveryReadyColour_ShowsAA_AndIsRaised()
    {
        var cut = Render();

        foreach (var key in new[] { "olive", "blue", "plum", "terracotta", "teal", "graphite" })
        {
            cut.Find($"[data-testid='sab-sw-{key}']").Click();

            Assert.EndsWith("· AA", cut.Find("[data-testid='sab-ratio']").TextContent.Trim());
        }

        Assert.Equal(6, _picked.Count);
    }

    [Fact]
    public void ACustomColourUnderAA_ShowsTheRedValueAndTheReason_AndIsNeverRaised()
    {
        var cut = Render();

        cut.Find("[data-testid='sab-custom']").Change("#b5652c");

        Assert.Empty(_picked);
        var value = cut.Find("[data-testid='sab-ratio']");
        Assert.Contains("sab-contrast-value--low", value.ClassName);
        Assert.Equal("4.1 · too low", value.TextContent.Trim());   // the best of the two inks (the dark one, 4.16), floored — never rounded up to read nearer AA
        Assert.NotNull(cut.Find("[data-testid='sab-why']"));
        Assert.Contains("sab-key--low", cut.Find("[data-testid='sab-key']").ClassName);
    }

    [Fact]
    public void ACustomColourThatHoldsAA_IsRaised()
    {
        var cut = Render();

        cut.Find("[data-testid='sab-custom']").Change("#2a4d8f");

        Assert.Equal(["#2a4d8f"], _picked);
        Assert.Empty(cut.FindAll("[data-testid='sab-why']"));
    }

    [Fact]
    public void ALightCustomColour_ThatOnlyTheDarkInkReads_UsesTheDarkInk()
    {
        var cut = Render("#f2c14e");

        Assert.Contains("sab-key--dark-ink", cut.Find("[data-testid='sab-key']").ClassName);
        Assert.Empty(cut.FindAll("[data-testid='sab-why']"));
    }

    [Fact]
    public void ASavedColourThatIsNotAReadyOne_ShowsOnTheCustomKey_AndNoSwatchIsChecked()
    {
        var cut = Render("#f2c14e");

        Assert.Empty(cut.FindAll("[role='radio'][aria-checked='true']"));
        Assert.Contains("sab-custom--on", cut.Find(".sab-custom").ClassName);
    }

    [Fact]
    public void ThePreview_NamesTheSpaceAndItsPlace_AndDrawsNoInlineStyle()
    {
        var cut = Render();

        Assert.Contains("Простір Дихання", cut.Find(".sab-preview-name").TextContent);
        Assert.Contains("Поділ, Київ", cut.Find(".sab-preview-kind").TextContent);
        Assert.DoesNotContain("style=", cut.Markup);   // CSP #602: the colour is an SVG fill, the ink a class
    }
}
