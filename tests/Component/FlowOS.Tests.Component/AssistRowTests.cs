using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace FlowOS.Tests.Component;

public sealed class AssistRowTests : FlowOSTestContext
{
    [Fact]
    public void Renders_AsLink_WithTitleContextDetail_WhenHrefSet()
    {
        var cut = Render<AssistRow>(p => p
            .Add(x => x.Icon, "plus")
            .Add(x => x.Title, "Додати клієнта")
            .Add(x => x.Context, "CRM")
            .Add(x => x.Detail, "учень або без акаунту")
            .Add(x => x.Href, "/admin/crm/new"));

        var link = cut.Find("a.asr");
        Assert.Equal("/admin/crm/new", link.GetAttribute("href"));
        Assert.Equal("Додати клієнта", cut.Find(".asr-title").TextContent);
        Assert.Equal("CRM", cut.Find(".asr-ctx").TextContent);
        Assert.Contains("учень", cut.Find(".asr-detail").TextContent);
    }

    [Fact]
    public void Renders_AsButton_AndInvokesOnClick_WhenOnClickSet()
    {
        var clicked = false;
        var cut = Render<AssistRow>(p => p
            .Add(x => x.Icon, "plus")
            .Add(x => x.Title, "Додати подію")
            .Add(x => x.Menu, true)
            .Add(x => x.OnClick, EventCallback.Factory.Create(this, () => clicked = true)));

        var button = cut.Find("button.asr");
        Assert.Equal("dialog", button.GetAttribute("aria-haspopup"));
        Assert.Empty(cut.FindAll("a.asr"));

        button.Click();
        Assert.True(clicked);
    }
}
