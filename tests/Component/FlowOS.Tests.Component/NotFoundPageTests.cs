using Bunit;
using FlowOS.Web.Components.Pages.Errors;
using Xunit;

namespace FlowOS.Tests.Component;

// D32-E1 (DEC-292) — the 404 screen: three address hints and two ways out, no dead end.
public sealed class NotFoundPageTests : FlowOSTestContext
{
    [Fact]
    public void Renders_ThreeAddressHints()
    {
        var cut = Render<NotFoundPage>();

        Assert.Equal(3, cut.FindAll(".nf-hint").Count);
        Assert.Contains("flowos.in.ua/s/", cut.Markup);
        Assert.Contains("flowos.in.ua/p/", cut.Markup);
    }

    [Fact]
    public void Offers_FindAClass_AndHome()
    {
        var cut = Render<NotFoundPage>();

        Assert.Equal("/practitioners", cut.Find("a.nf-primary").GetAttribute("href"));
        Assert.Equal("/", cut.Find("a.nf-secondary").GetAttribute("href"));
    }
}
