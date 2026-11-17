using System.Globalization;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

public sealed class FlowIconTests : FlowOSTestContext
{
    // #5711 — `_sw` interpolated its stroke-width with the AMBIENT culture, so on uk-UA (the default)
    // the value rendered with a decimal comma ("1,32"), which is not a valid SVG length: the browser
    // drops the attribute and every stroked icon falls back to width 1. Pinned directly against the
    // rendered attribute, not just the format-string source, because a naive future edit to `_sw` could
    // reintroduce the ambient-culture separator without touching the invariant-culture keyword.
    [Fact]
    public void StrokeWidth_UsesTheInvariantSeparator_UnderUkrainianCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("uk-UA");

            // Size=20 → 1.1 * 24 / 20 = 1.32 — fractional, so it exercises the ":F2" path this bug
            // lives in rather than a value that happens to round to a whole number.
            var cut = Render<FlowIcon>(p => p.Add(x => x.Name, "search").Add(x => x.Size, 20));
            var strokeWidth = cut.Find("svg").GetAttribute("stroke-width")!;

            Assert.DoesNotContain(",", strokeWidth);
            Assert.Equal(1.32, double.Parse(strokeWidth, CultureInfo.InvariantCulture), precision: 2);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    // D33-I1 (DEC-300) — the line is 1.1 px on SCREEN at every size: `_sw = 1.1 × 24 / Size`, so the
    // stroke scales back to a constant 1.1 device-px once the svg is drawn at `Size`. The old gradient
    // (1.3/1.5/1.75 by tier) is gone; the value depends only on Size now.
    [Theory]
    [InlineData(16, 1.65)] // 1.1 * 24 / 16
    [InlineData(20, 1.32)] // 1.1 * 24 / 20
    [InlineData(24, 1.10)] // 1.1 * 24 / 24 — a whole 1.1 px at the base size
    public void StrokeWidth_RendersAConstantOnePointOnePxLine(int size, double expected)
    {
        var cut = Render<FlowIcon>(p => p.Add(x => x.Name, "search").Add(x => x.Size, size));
        var strokeWidth = cut.Find("svg").GetAttribute("stroke-width")!;

        Assert.Equal(expected, double.Parse(strokeWidth, CultureInfo.InvariantCulture), precision: 2);
    }

    // D33-I2 — with no State the base glyph renders exactly as before: no mask, no corner sign.
    [Fact]
    public void State_None_IsTheDefault_AndAddsNoMask()
    {
        var cut = Render<FlowIcon>(p => p.Add(x => x.Name, "calendar"));

        Assert.Empty(cut.FindAll("mask"));
        Assert.Empty(cut.FindAll("g[mask]"));
    }

    // D33-I2 — a State cuts a hole in the base (through a <mask>) and draws the sign on top. Check is a
    // currentColor stroke; the dots are the only coloured signs.
    [Fact]
    public void State_CutsOutTheBaseAndDrawsTheSign()
    {
        var cut = Render<FlowIcon>(p => p.Add(x => x.Name, "calendar").Add(x => x.State, FlowIconState.Check));

        var mask = cut.Find("mask");
        var maskId = mask.GetAttribute("id")!;
        // The base glyph is wrapped in a group that references the mask by that exact id.
        var masked = cut.Find("g[mask]");
        Assert.Equal($"url(#{maskId})", masked.GetAttribute("mask"));
        // The cut-out is a filled circle at the corner inside the mask.
        Assert.Contains(cut.FindAll("mask circle"), c => c.GetAttribute("cx") == "18.5" && c.GetAttribute("cy") == "5.5");
    }

    [Fact]
    public void State_TakeDot_CarriesTheTakeColour()
    {
        var cut = Render<FlowIcon>(p => p.Add(x => x.Name, "mail").Add(x => x.State, FlowIconState.TakeDot));

        Assert.Contains("var(--take)", cut.Markup);
    }

    // D33-K-I2 — the mask id is unique PER INSTANCE: two FlowIcon on one page must not share a <mask>,
    // or the first instance's cut-out clips the second.
    [Fact]
    public void State_MaskId_IsUniquePerInstance()
    {
        var first = Render<FlowIcon>(p => p.Add(x => x.Name, "calendar").Add(x => x.State, FlowIconState.Plus));
        var second = Render<FlowIcon>(p => p.Add(x => x.Name, "calendar").Add(x => x.State, FlowIconState.Plus));

        var firstId = first.Find("mask").GetAttribute("id")!;
        var secondId = second.Find("mask").GetAttribute("id")!;

        Assert.NotEqual(firstId, secondId);
        Assert.StartsWith("fi-m-", firstId);
    }

    // #10560 (boards AlarmManual / AlarmManualOn): the dock key of an announced alarm is a siren, not the warning triangle.
    [Fact]
    public void Siren_DrawsTheLampAndItsRays_NotTheTriangle()
    {
        var cut = Render<FlowIcon>(p => p.Add(x => x.Name, "siren"));

        Assert.Equal(2, cut.FindAll("svg path").Count);
        Assert.Contains("M12 3v2", cut.Markup);
    }
}
