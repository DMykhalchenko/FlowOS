using System.Globalization;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class FlowLanguageSwitcherTests : FlowOSTestContext
{
    [Fact]
    public void RendersSingleCycleButton_ShowingActiveLanguage_WithNextAsCultureValue()
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("en");
            var cut = Render<FlowLanguageSwitcher>();

            var form = cut.Find("form.flow-lang-switch");
            Assert.Equal("post", form.GetAttribute("method"));
            Assert.Equal("/culture/set", form.GetAttribute("action"));

            // OS-style: one control shows the ACTIVE language; clicking submits the NEXT culture.
            var btn = cut.Find("button.flow-lang-cycle");
            Assert.Equal("EN", btn.TextContent.Trim());
            Assert.Equal("uk", btn.GetAttribute("value"));
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    [Fact]
    public void Ukrainian_ShowsUaBadge_AndCyclesToEnglish_KeepingIsoCultureValue()
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            var cut = Render<FlowLanguageSwitcher>();

            var btn = cut.Find("button.flow-lang-cycle");
            Assert.Equal("UA", btn.TextContent.Trim());     // badge for the active language
            Assert.Equal("en", btn.GetAttribute("value"));  // clicking cycles to the next culture
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    [Fact]
    public void ReturnUrl_ReflectsCurrentPage_ForRedirectBack()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("admin/crm");

        var cut = Render<FlowLanguageSwitcher>();

        Assert.Equal("/admin/crm", cut.Find("input[name=returnUrl]").GetAttribute("value"));
    }
}
