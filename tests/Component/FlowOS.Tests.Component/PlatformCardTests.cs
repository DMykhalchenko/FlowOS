using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>The list-and-card zones of the /platform frame (#8400), against the boards PlatformUsers and PlatformLeads.</summary>
public sealed class PlatformCardTests : FlowOSTestContext
{
    [Fact]
    public void Card_IsALandmarkNamedByItsTitle()
    {
        var cut = Render<PlatformCard>(p => p.Add(c => c.Title, "Студія «Кора»").Add(c => c.Eyebrow, "Лід · сьогодні 11:20"));

        var aside = cut.Find("aside.plc");
        var title = cut.Find("h2.plc-title");
        Assert.Equal(title.Id, aside.GetAttribute("aria-labelledby"));
        Assert.Equal("Студія «Кора»", title.TextContent);
        Assert.Equal("Лід · сьогодні 11:20", cut.Find(".plc-eyebrow").TextContent);
    }

    [Fact]
    public void Card_WithoutEyebrowOrActions_DrawsNeither()
    {
        var cut = Render<PlatformCard>(p => p.Add(c => c.Title, "Ірина М."));

        Assert.Empty(cut.FindAll(".plc-eyebrow"));
        Assert.Empty(cut.FindAll(".plc-actions"));
    }

    [Fact]
    public void Card_PutsItsBodyBeforeItsActions()
    {
        var cut = Render<PlatformCard>(p => p
            .Add(c => c.Title, "Ірина М.")
            .AddChildContent("<p>те саме імʼя</p>")
            .Add(c => c.Actions, (RenderFragment)(b => b.AddMarkupContent(0, "<button>Обʼєднати в A</button>"))));

        Assert.Contains("те саме імʼя", cut.Find(".plc-body").TextContent);
        var markup = cut.Markup;
        Assert.True(markup.IndexOf("plc-body", StringComparison.Ordinal) < markup.IndexOf("plc-actions", StringComparison.Ordinal));
        Assert.Contains("Обʼєднати в A", cut.Find(".plc-actions").TextContent);
    }

    [Fact]
    public void Split_ShowsTheCard_WhenARowIsChosen()
    {
        var cut = Render<PlatformSplit>(p => p
            .Add(c => c.List, (RenderFragment)(b => b.AddMarkupContent(0, "<ul id=\"rows\"></ul>")))
            .Add(c => c.Card, (RenderFragment)(b => b.AddMarkupContent(0, "<aside id=\"the-card\"></aside>")))
            .Add(c => c.EmptyHint, "Оберіть рядок"));

        Assert.Single(cut.FindAll(".pls-list #rows"));
        Assert.Single(cut.FindAll(".pls-card #the-card"));
        Assert.Empty(cut.FindAll(".pls-empty"));
    }

    [Fact]
    public void Split_MarksThePickedState_ForTheNarrowSwap()
    {
        var cut = Render<PlatformSplit>(p => p
            .Add(c => c.List, (RenderFragment)(b => b.AddMarkupContent(0, "<ul></ul>")))
            .Add(c => c.Picked, true));

        Assert.Contains("pls--picked", cut.Find(".pls").ClassName);
        Assert.DoesNotContain("pls--picked", Render<PlatformSplit>(p => p.Add(c => c.List, (RenderFragment)(b => b.AddMarkupContent(0, "<ul></ul>")))).Find(".pls").ClassName);
    }

    [Fact]
    public void Card_DrawsTheBeforeSlotAboveTheEyebrow()
    {
        var cut = Render<PlatformCard>(p => p
            .Add(c => c.Title, "Ірина М.")
            .Add(c => c.Eyebrow, "Лід")
            .Add(c => c.Before, (RenderFragment)(b => b.AddMarkupContent(0, "<button id=\"back\"></button>"))));

        var markup = cut.Markup;
        Assert.True(markup.IndexOf("id=\"back\"", StringComparison.Ordinal) < markup.IndexOf("plc-eyebrow", StringComparison.Ordinal));
    }

    [Fact]
    public void Split_SaysSo_WhenNoRowIsChosen_AndKeepsTheZone()
    {
        var cut = Render<PlatformSplit>(p => p
            .Add(c => c.List, (RenderFragment)(b => b.AddMarkupContent(0, "<ul></ul>")))
            .Add(c => c.EmptyHint, "Оберіть рядок"));

        Assert.Equal("Оберіть рядок", cut.Find(".pls-card .pls-empty").TextContent);
    }
}
