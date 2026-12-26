using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace FlowOS.Tests.Component;

// D52-K4 (boards DeskFeedHeadActions, DeskKeyStyleActual): the page actions of a feed screen as round keys in the head from 1024 px — one-word label under the circle, the full text as the accessible name, the create key marked.
public sealed class FlowHeadActionsTests : FlowOSTestContext
{
    [Fact]
    public void EachAction_IsAKey_WithItsOneWordLabel_AndTheFullTextAsItsAccessibleName()
    {
        var ran = false;
        var cut = Render<FlowHeadActions>(p => p
            .Add(x => x.Label, "Дії")
            .Add(x => x.Actions,
            [
                new DockPageAction("Записати платіж", "plus", Create: true, OnClick: EventCallback.Factory.Create(this, () => ran = true), HeadLabel: "Платіж", AriaLabel: "Записати отриманий платіж"),
                new DockPageAction("Надіслати посилання", "link", Href: "/admin/payments/checkout", HeadLabel: "Посилання", AriaLabel: "Надіслати посилання на оплату"),
            ]));

        var cells = cut.FindAll(".fha-cell");
        Assert.Equal(["Платіж", "Посилання"], cells.Select(c => c.QuerySelector(".fha-label")!.TextContent).ToList());
        Assert.Equal(["Записати отриманий платіж", "Надіслати посилання на оплату"], cells.Select(c => c.GetAttribute("aria-label")).ToList());
        Assert.Contains("fha-cell--create", cells[0].GetAttribute("class") ?? string.Empty);
        Assert.DoesNotContain("fha-cell--create", cells[1].GetAttribute("class") ?? string.Empty);
        Assert.Equal("BUTTON", cells[0].TagName);
        Assert.Equal("A", cells[1].TagName);
        Assert.Equal("/admin/payments/checkout", cells[1].GetAttribute("href"));

        cells[0].Click();
        Assert.True(ran);
    }

    [Fact]
    public void AFullTextWithoutTheWrittenWord_IsPrefixedByIt_SoTheKeyCanBeNamedAsItReads()
    {
        var cut = Render<FlowHeadActions>(p => p.Add(x => x.Actions,
        [
            new DockPageAction("Додати учня", "person_add", OnClick: EventCallback.Factory.Create(this, () => { }), HeadLabel: "Учень"),
        ]));

        Assert.Equal("Учень: Додати учня", cut.Find(".fha-cell").GetAttribute("aria-label"));
    }

    [Fact]
    public void WithoutActions_NothingIsDrawn()
    {
        var cut = Render<FlowHeadActions>(p => p.Add(x => x.Actions, []));

        Assert.Empty(cut.FindAll(".fha"));
    }
}
