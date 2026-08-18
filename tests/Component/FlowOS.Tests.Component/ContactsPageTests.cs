using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Pricing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Component;

// #4161 — canon: docs/ui/pages/contacts/spec.md. This page reuses PricingCatalogueOptions.Merchant,
// the same "Pricing" config section /pricing already binds — no new configuration surface for the same
// six facts. The case worth guarding is the same one PricingPageTests guards: rows with no configured
// value must be OMITTED, never rendered empty, because an empty requisite reads to an acquirer reviewer
// as a missing legal entity.
public sealed class ContactsPageTests : FlowOSTestContext
{
    [Fact]
    public void WithNoMerchantData_ShowsTheHonestEmptyNote_AndNoRows()
    {
        WireUp(new PricingCatalogueOptions());

        var cut = Render<ContactsPage>();

        Assert.Empty(cut.FindAll(".ct-row"));
        Assert.Single(cut.FindAll(".ct-empty"));
    }

    [Fact]
    public void WithFullMerchantData_RendersAllSixRows()
    {
        WireUp(new PricingCatalogueOptions
        {
            Merchant = new PricingMerchantOptions
            {
                LegalName = "ФОП Тестовий Т. Т.",
                RegistrationId = "1234567890",
                Address = "м. Київ, вул. Тестова, 1",
                Email = "hello@flowos.in.ua",
                Phone = "+380000000000",
                SupportHours = "Пн–Пт, 10:00–18:00",
            },
        });

        var cut = Render<ContactsPage>();

        Assert.Equal(6, cut.FindAll(".ct-row").Count);
        Assert.Empty(cut.FindAll(".ct-empty"));
        Assert.Contains("ФОП Тестовий Т. Т.", cut.Markup);
        Assert.Contains("hello@flowos.in.ua", cut.Markup);
    }

    // The row count must track the value count, not the field count: a page that always rendered six
    // rows with some left blank would still pass a contains-check on the configured values.
    [Fact]
    public void WithPartialMerchantData_RendersOnlyTheRowsThatHaveValues()
    {
        WireUp(new PricingCatalogueOptions
        {
            Merchant = new PricingMerchantOptions
            {
                LegalName = "ФОП Тестовий Т. Т.",
                Email = "hello@flowos.in.ua",
            },
        });

        var cut = Render<ContactsPage>();

        Assert.Equal(2, cut.FindAll(".ct-row").Count);
        Assert.DoesNotContain(cut.FindAll(".ct-val"), v => string.IsNullOrWhiteSpace(v.TextContent));
    }

    [Fact]
    public void AlwaysLinksTheLegalSiblings()
    {
        WireUp(new PricingCatalogueOptions());

        var cut = Render<ContactsPage>();

        Assert.Single(cut.FindAll("a[href='/offer']"));
        Assert.Single(cut.FindAll("a[href='/refund-policy']"));
        Assert.Single(cut.FindAll("a[href='/privacy']"));
    }

    // Same rule PricingPageTests pins for /pricing (AC #5 of #4161): LandingLayout's banner is the only
    // language switcher on any public page.
    [Fact]
    public void DoesNotRenderItsOwnLanguageSwitcher()
    {
        WireUp(new PricingCatalogueOptions());

        var cut = Render<ContactsPage>();

        Assert.Empty(cut.FindAll("form[action='/culture/set']"));
    }

    private void WireUp(PricingCatalogueOptions options) =>
        Services.AddSingleton<IOptions<PricingCatalogueOptions>>(Options.Create(options));
}
