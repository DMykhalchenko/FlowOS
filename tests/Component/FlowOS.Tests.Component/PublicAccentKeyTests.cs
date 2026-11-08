// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// #7439, DEC-259 / D52-P4 (boards SpacePublic, DeskSpacePublic): the space's accent fills its main booking key and nothing else; a space with no accent keeps the glass plate / tinted pill.
public sealed class PublicAccentKeyTests : FlowOSTestContext
{
    private IRenderedComponent<PublicHero> Hero(string? hex, string? ink = null) =>
        Render<PublicHero>(p => p
            .Add(c => c.Title, "Простір Дихання")
            .Add(c => c.BookHref, "/s/x/book/1")
            .Add(c => c.BookTitle, "Записатися")
            .Add(c => c.AccentHex, hex)
            .Add(c => c.AccentInkHex, ink));

    [Fact]
    public void Hero_WithAnAccent_FillsTheMainKeyWithIt_AndTheLightInk()
    {
        var key = Hero("#2f6f6a", "#f8f3ea").Find("a.pub-hero-book");

        Assert.Contains("pub-hero-book--accent", key.ClassName);
        Assert.DoesNotContain("pub-hero-book--dark-ink", key.ClassName);
        Assert.Equal("#2f6f6a", key.QuerySelector("svg rect")!.GetAttribute("fill"));
        Assert.Contains("Записатися", key.TextContent);
    }

    [Fact]
    public void Hero_WithALightAccent_UsesTheDarkInk()
    {
        var key = Hero("#f2c14e", "#181712").Find("a.pub-hero-book");

        Assert.Contains("pub-hero-book--dark-ink", key.ClassName);
    }

    [Fact]
    public void Hero_WithNoAccent_KeepsTheGlassPlate_AndDrawsNoFill()
    {
        var key = Hero(null).Find("a.pub-hero-book");

        Assert.DoesNotContain("pub-hero-book--accent", key.ClassName);
        Assert.Empty(key.QuerySelectorAll("svg"));
    }

    [Fact]
    public void Hero_DrawsNoInlineStyle_ForTheAccent()
    {
        Assert.DoesNotContain("style=", Hero("#2f6f6a", "#f8f3ea").Markup);   // CSP #602: the colour is an SVG fill, the ink a class
    }

    private IRenderedComponent<PublicDeskFrame> Desk(string? hex, string? ink = null) =>
        Render<PublicDeskFrame>(p => p
            .Add(c => c.BookHref, "/s/x/book/1")
            .Add(c => c.BookTitle, "Записатися")
            .Add(c => c.BookWhen, "найближче — сьогодні, 19:00")
            .Add(c => c.AccentHex, hex)
            .Add(c => c.AccentInkHex, ink));

    [Fact]
    public void Desk_WithAnAccent_FillsThePillWithIt()
    {
        var key = Desk("#3d5a80", "#f8f3ea").Find("a.pub-desk-book");

        Assert.Contains("pub-desk-book--accent", key.ClassName);
        Assert.Equal("#3d5a80", key.QuerySelector("svg rect")!.GetAttribute("fill"));
        Assert.Contains("найближче — сьогодні, 19:00", key.TextContent);
    }

    [Fact]
    public void Desk_WithNoAccent_KeepsTheTintedPill()
    {
        var key = Desk(null).Find("a.pub-desk-book");

        Assert.DoesNotContain("pub-desk-book--accent", key.ClassName);
        Assert.Empty(key.QuerySelectorAll("svg"));
    }
}
