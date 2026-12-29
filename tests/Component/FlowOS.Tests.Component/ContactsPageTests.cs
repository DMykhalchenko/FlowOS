using FlowOS.Modules.Telegram.Application;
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

        // The feedback row leads inside the site, so it is the one row that needs no configuration.
        Assert.Single(cut.FindAll(".ct-row"));
        Assert.Equal("/feedback", cut.Find(".ct-row .ct-action").GetAttribute("href"));
        Assert.Single(cut.FindAll(".ct-empty"));
    }

    [Fact]
    public void WithFullMerchantData_RendersEveryRow_InTheBoardsOrder()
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
                SupportBot = "@flowos_support_bot",
            },
        });

        var cut = Render<ContactsPage>();

        // Board Contacts: support bot, mail, feedback, operator, address — then the two plain rows.
        Assert.Equal(7, cut.FindAll(".ct-row").Count);
        Assert.Empty(cut.FindAll(".ct-empty"));
        Assert.Equal(
            ["Support", "Email", "Feedback about FlowOS", "Platform operator", "Mailing address", "Phone", "Support hours"],
            cut.FindAll(".ct-key").Select(k => k.TextContent));
        Assert.Equal("ФОП Тестовий Т. Т. · Reg. no. 1234567890", cut.FindAll(".ct-val")[3].TextContent);
        Assert.Equal("https://t.me/flowos_support_bot", cut.FindAll(".ct-action")[0].GetAttribute("href"));
        Assert.Equal("mailto:hello@flowos.in.ua", cut.FindAll(".ct-action")[1].GetAttribute("href"));
    }

    // The operator is a ФОП: «ЄДРПОУ» is a company's code, and /terms and /offer call the same number «РНОКПП».
    [Fact]
    [UkCulture]
    public void Operator_IsNamedWithTheTaxNumberOfASoleProprietor()
    {
        WireUp(new PricingCatalogueOptions
        {
            Merchant = new PricingMerchantOptions { LegalName = "ФОП Тестовий Т. Т.", RegistrationId = "1234567890" },
        });

        var cut = Render<ContactsPage>();

        Assert.Contains(cut.FindAll(".ct-val"), v => v.TextContent == "ФОП Тестовий Т. Т. · РНОКПП 1234567890");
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

        Assert.Equal(3, cut.FindAll(".ct-row").Count);
        Assert.DoesNotContain(cut.FindAll(".ct-val"), v => string.IsNullOrWhiteSpace(v.TextContent));
    }

    // #7595 DoD — «/pricing and /contacts read the same object»: one value in the options reaches both
    // pages, so a requisite edited in configuration cannot differ between them.
    [Fact]
    public void PricingAndContacts_ShowTheSameMerchantValues()
    {
        WireUp(new PricingCatalogueOptions
        {
            Merchant = new PricingMerchantOptions { LegalName = "ФОП Єдине Джерело", Email = "one@flowos.in.ua" },
        });

        var contacts = Render<ContactsPage>().Markup;
        var pricing = Render<PricingPage>().Markup;

        Assert.Contains("ФОП Єдине Джерело", contacts);
        Assert.Contains("ФОП Єдине Джерело", pricing);
        Assert.Contains("one@flowos.in.ua", contacts);
        Assert.Contains("one@flowos.in.ua", pricing);
    }

    // #9308 — a stand that configured the platform bot but never Pricing:Merchant:SupportBot (staging) showed no
    // support row at all. An explicit SupportBot still wins.
    [Fact]
    public void SupportRow_FallsBackToThePlatformBotUsername()
    {
        WireUp(new PricingCatalogueOptions(), new PlatformTelegramBotOptions { BotUsername = "flowos_platform_bot" });

        var cut = Render<ContactsPage>();

        Assert.Equal(2, cut.FindAll(".ct-row").Count);
        Assert.Equal("Support", cut.FindAll(".ct-key")[0].TextContent);
        Assert.Equal("https://t.me/flowos_platform_bot", cut.FindAll(".ct-action")[0].GetAttribute("href"));
    }

    [Fact]
    public void SupportRow_PrefersAnExplicitSupportBot()
    {
        WireUp(
            new PricingCatalogueOptions { Merchant = new PricingMerchantOptions { SupportBot = "@flowos_support_bot" } },
            new PlatformTelegramBotOptions { BotUsername = "flowos_platform_bot" });

        var cut = Render<ContactsPage>();

        Assert.Equal("https://t.me/flowos_support_bot", cut.FindAll(".ct-action")[0].GetAttribute("href"));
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

    private void WireUp(PricingCatalogueOptions options, PlatformTelegramBotOptions? bot = null)
    {
        Services.AddSingleton<IOptions<PricingCatalogueOptions>>(Options.Create(options));
        Services.AddSingleton<IOptions<PlatformTelegramBotOptions>>(Options.Create(bot ?? new PlatformTelegramBotOptions()));
    }
}
