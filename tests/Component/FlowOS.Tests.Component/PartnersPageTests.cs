// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Partners;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #12823 — /partners (boards PartnersPhone, Partners): the owner's terms of the partner role.
public sealed class PartnersPageTests : FlowOSTestContext
{
    [Fact]
    public void ShowsBothRoles_TheSharesAndWhatTheClientSees()
    {
        var cut = Render<PartnersPage>();

        var roles = cut.FindAll(".pt-role");
        Assert.Equal(["Порадив", "Супроводжує"], roles.Select(r => r.QuerySelector("h3")!.TextContent).ToArray());
        Assert.Equal(PartnersCopy.Roles.Select(r => r.Share), roles.Select(r => r.QuerySelector(".pt-role-share")!.TextContent));
        Assert.Equal(PartnersCopy.ClientQuote, cut.Find(".pt-quote").TextContent);
    }

    // #13079 — the one-off 300 UAH for a space without Pro, and the cap shared with the teacher payout (boards Partners, PartnersPhone).
    [Fact]
    public void StatesTheSpaceWithoutProPayout_AndOneCapForBothPayouts()
    {
        var cut = Render<PartnersPage>();

        var texts = cut.FindAll("p.pt-text").Select(p => p.TextContent).ToArray();
        Assert.Contains(PartnersCopy.WithoutPro, texts);
        Assert.Contains(PartnersCopy.WithoutProSpace, texts);
        Assert.DoesNotContain("до 15", PartnersCopy.WithoutPro);
        Assert.Contains("за викладачів і за простори разом до 15 на всіх партнерів", PartnersCopy.WithoutProSpace);
        Assert.True(Array.IndexOf(texts, PartnersCopy.WithoutPro) < Array.IndexOf(texts, PartnersCopy.WithoutProSpace));
    }

    [Fact]
    public void LinksTheRepositoryAndTheContactAddress()
    {
        var cut = Render<PartnersPage>();

        Assert.Equal(["https://github.com/DMykhalchenko/FlowOS", "mailto:contacts@flowos.in.ua"], cut.FindAll("a.pt-link").Select(a => a.GetAttribute("href")!).ToArray());
    }

    // #13019: the way into the developer console shows only while its flag is on (the flag off is the test above).
    [Fact]
    public void LinksTheDeveloperConsole_WhenItsFlagIsOn()
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.DeveloperPlatformConsole));

        var cut = Render<PartnersPage>();

        Assert.Contains("/developer", cut.FindAll("a.pt-link").Select(a => a.GetAttribute("href")));
    }

    [Fact]
    public void KeepsTheExampleAnExample()
    {
        var cut = Render<PartnersPage>();

        Assert.Contains("Це приклад розрахунку, а не обіцянка доходу.", cut.Markup);
    }

    // The example is worked from the Pro month prices: a price change makes the page wrong until the owner gives a new example.
    [Fact]
    public void TheExample_IsHalfOfTheProMonthPrices()
    {
        var studio = SubscriptionPlanPricing.PriceFor(SubscriptionSubjectKind.Studio, BillingPeriod.Month).Uah / 2;
        var practitioner = SubscriptionPlanPricing.PriceFor(SubscriptionSubjectKind.Practitioner, BillingPeriod.Month).Uah / 2;

        Assert.Equal(750m, studio);
        Assert.Equal(250m, practitioner);
        Assert.Equal(3500m, 3 * studio + 5 * practitioner);
    }
}
