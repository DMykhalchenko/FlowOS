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

    // D33-I3 (DEC-300, #7548) — the 14 base+state pairs of the board IconAudit, each at the three sizes the
    // line weight is specified for (16 / 20 / 24). Both themes draw the same markup: the stroke is
    // currentColor and only the two dots take --take / --fire, which the theme resolves.
    public static TheoryData<string, FlowIconState> Pairs => new()
    {
        { "calendar", FlowIconState.Plus },
        { "calendar", FlowIconState.Check },
        { "calendar", FlowIconState.Clock },
        { "calendar", FlowIconState.Cross },
        { "person", FlowIconState.Plus },
        { "person", FlowIconState.Check },
        { "person", FlowIconState.Clock },
        { "mail", FlowIconState.TakeDot },
        { "studio", FlowIconState.Plus },
        { "studio", FlowIconState.FireDot },
        { "ticket", FlowIconState.Check },
        { "ticket", FlowIconState.Clock },
        { "bell", FlowIconState.TakeDot },
        { "bell", FlowIconState.FireDot },
    };

    [Theory]
    [MemberData(nameof(Pairs))]
    public void Pair_DrawsTheBoardBase_CutsTheCorner_AndKeepsTheSignInsideTheCutOut(string name, FlowIconState state)
    {
        foreach (var size in new[] { 16, 20, 24 })
        {
            var cut = Render<FlowIcon>(p => p.Add(x => x.Name, name).Add(x => x.State, state).Add(x => x.Size, size));

            var svg = cut.Find("svg");
            Assert.Equal(size.ToString(CultureInfo.InvariantCulture), svg.GetAttribute("width"));
            Assert.Equal(1.1 * 24 / size, double.Parse(svg.GetAttribute("stroke-width")!, CultureInfo.InvariantCulture), precision: 2);

            var masked = cut.Find("g[mask]");
            Assert.Equal($"url(#{cut.Find("mask").GetAttribute("id")})", masked.GetAttribute("mask"));
            Assert.NotEmpty(masked.QuerySelectorAll("path, rect, circle"));
            Assert.DoesNotContain(masked.QuerySelectorAll("circle"), c => c.GetAttribute("r") == "9");
        }
    }

    // The base is drawn so the corner carries no meaning: nothing of it reaches the (18.5, 5.5) sign, and the
    // sign is the only thing drawn outside the masked group.
    [Theory]
    [MemberData(nameof(Pairs))]
    public void Pair_DrawsExactlyOneSign_OutsideTheMaskedBase(string name, FlowIconState state)
    {
        var cut = Render<FlowIcon>(p => p.Add(x => x.Name, name).Add(x => x.State, state));

        var sign = cut.FindAll("svg > g").Single(g => g.GetAttribute("mask") is null);
        Assert.NotEmpty(sign.Children);
        Assert.Contains(state is FlowIconState.TakeDot or FlowIconState.FireDot ? "var(--" : "currentColor", cut.Markup);
    }

    [Theory]
    [InlineData("person")]
    [InlineData("studio")]
    [InlineData("ticket")]
    [InlineData("learning")]
    public void NewBases_HaveAGlyphOfTheirOwn_NotTheFallbackCircle(string name)
    {
        var cut = Render<FlowIcon>(p => p.Add(x => x.Name, name));

        Assert.DoesNotContain(cut.FindAll("circle"), c => c.GetAttribute("r") == "9");
        Assert.Empty(cut.FindAll("mask"));
    }

    // D33-I3 (#7548): `learning` is the board IconLearning's book at 16 / 20 / 24, the line 1.1 px on screen, and every
    // state of the matrix cuts the corner without touching it (the book lies below y = 11.1).
    private const string Book = "M12 13.5C10 12 6.5 11.7 3 12.2v8c3.5-.5 7 0 9 1.5 2-1.5 5.5-2 9-1.5v-8c-3.5-.5-7-.2-9 1.3zM12 13.5v8";

    [Theory]
    [InlineData(16)]
    [InlineData(20)]
    [InlineData(24)]
    public void Learning_IsTheBoardsBook_AtEverySize(int size)
    {
        var cut = Render<FlowIcon>(p => p.Add(x => x.Name, "learning").Add(x => x.Size, size));

        Assert.Equal(Book, cut.Find("svg > path").GetAttribute("d"));
        Assert.Equal(1.1 * 24 / size, double.Parse(cut.Find("svg").GetAttribute("stroke-width")!, CultureInfo.InvariantCulture), precision: 2);
    }

    [Theory]
    [InlineData(FlowIconState.Plus)]
    [InlineData(FlowIconState.Check)]
    [InlineData(FlowIconState.Clock)]
    [InlineData(FlowIconState.Cross)]
    [InlineData(FlowIconState.TakeDot)]
    [InlineData(FlowIconState.FireDot)]
    public void Learning_WithAState_IsTheBookUnderTheMask(FlowIconState state)
    {
        var cut = Render<FlowIcon>(p => p.Add(x => x.Name, "learning").Add(x => x.State, state));

        Assert.Equal(Book, cut.Find("g[mask] > path").GetAttribute("d"));
    }

    // D33-K-I2: the other names are not touched — `calendar`, `mail` and `bell` without a State keep their glyph.
    [Theory]
    [InlineData("calendar", """<rect x="3" y="4" width="18" height="17" rx="2""")]
    [InlineData("mail", """<rect x="3" y="5" width="18" height="14" rx="2""")]
    [InlineData("bell", "M12,3 C8.69,3 6,5.69 6,9")]
    public void WithoutAState_TheExistingBase_IsUnchanged(string name, string fragment)
    {
        var cut = Render<FlowIcon>(p => p.Add(x => x.Name, name));

        Assert.Contains(fragment, cut.Markup);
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
