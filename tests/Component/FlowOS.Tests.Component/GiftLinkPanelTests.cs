using Bunit;
using FlowOS.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Xunit;

namespace FlowOS.Tests.Component;

// #8103 — share.js only copies or shares a link. A failed import (a versioned asset gone after a deploy, a network error) used to escape the click handler,
// end the circuit and raise a prod S2 alert; now the panel stays, the link and QR still show, and the button reports nothing copied.
public sealed class GiftLinkPanelTests : FlowOSTestContext
{
    [Fact]
    public void AFailedImportOfTheShareModule_KeepsThePanel_AndCopiesNothing()
    {
        Services.AddSingleton<IJSRuntime>(new FailingImportJsRuntime(JSInterop.JSRuntime, "share"));

        var cut = Render<GiftLinkPanel>(p => p
            .Add(c => c.Link, "https://flowos.in.ua/gift/abc")
            .Add(c => c.ShareTitle, "Подарунок"));

        var before = cut.Find(".gift-link__copy").TextContent;
        cut.Find(".gift-link__copy").Click();

        Assert.NotEmpty(cut.FindAll(".gift-link__qr"));
        Assert.NotEmpty(cut.FindAll(".gift-link__url"));
        Assert.Equal(before, cut.Find(".gift-link__copy").TextContent);
    }
}
