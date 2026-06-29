using System.Globalization;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class FlowLanguageSwitcherTests : FlowOSTestContext
{
    [Fact]
    public void Renders_BothLanguages_AsCultureSubmitButtons()
    {
        var cut = Render<FlowLanguageSwitcher>();

        var form = cut.Find("form.flow-lang-switch");
        Assert.Equal("post", form.GetAttribute("method"));
        Assert.Equal("/culture/set", form.GetAttribute("action"));

        var buttons = cut.FindAll("button.flow-lang-option");
        Assert.Collection(buttons,
            en => Assert.Equal("en", en.GetAttribute("value")),
            uk => Assert.Equal("uk", uk.GetAttribute("value")));
    }

    [Fact]
    public void Ukrainian_DisplaysUaBadge_WhileKeepingUkCultureValue()
    {
        var cut = Render<FlowLanguageSwitcher>();

        var uk = cut.FindAll("button.flow-lang-option").Single(b => b.GetAttribute("value") == "uk");
        var en = cut.FindAll("button.flow-lang-option").Single(b => b.GetAttribute("value") == "en");

        Assert.Equal("UA", uk.TextContent.Trim());
        Assert.Equal("uk", uk.GetAttribute("value"));   // culture code stays ISO 639-1
        Assert.Equal("EN", en.TextContent.Trim());
    }

    [Fact]
    public void MarksActiveCulture_FromCurrentUiCulture()
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            var cut = Render<FlowLanguageSwitcher>();

            var uk = cut.FindAll("button.flow-lang-option").Single(b => b.GetAttribute("value") == "uk");
            var en = cut.FindAll("button.flow-lang-option").Single(b => b.GetAttribute("value") == "en");

            Assert.Contains("is-active", uk.GetAttribute("class") ?? string.Empty);
            Assert.Equal("true", uk.GetAttribute("aria-current"));
            Assert.True(uk.HasAttribute("disabled"));   // current language is state, not an action
            Assert.DoesNotContain("is-active", en.GetAttribute("class") ?? string.Empty);
            Assert.Null(en.GetAttribute("aria-current"));
            Assert.False(en.HasAttribute("disabled"));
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
