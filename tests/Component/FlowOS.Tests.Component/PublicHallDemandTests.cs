// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Leasing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #12320 layer 8 (boards HallDemandPublic, DeskHallDemandPublic): the public «Шукають зал» — a card per request, no name, the city and district chips, the offer key and the empty state.
public sealed class PublicHallDemandTests : FlowOSTestContext
{
    private static readonly ICityReference Cities = JsonCityReference.FromJson("""
        { "version": "v1", "cities": [
          { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [], "districts": [ { "slug": "podil", "nameUk": "Поділ", "locativeUk": "на Подолі" }, { "slug": "obolon", "nameUk": "Оболонь", "locativeUk": "на Оболоні" } ] },
          { "slug": "lviv", "nameUk": "Львів", "locativeUk": "у Львові", "aliases": [] } ] }
        """);

    private static readonly ICatalogueReader Catalogue = JsonCatalogueReader.FromJson("""
        { "version": "v1", "disciplines": [ { "name": "yoga", "element": "Wood" } ], "groups": [], "entries": [] }
        """);

    private sealed class FakeDemand(params PublicHallDemandCard[] cards) : IPublicHallDemandClient
    {
        public Task<IReadOnlyList<PublicHallDemandCard>> GetAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<PublicHallDemandCard>>(cards);
    }

    private static PublicHallDemandCard Card(string city, string? district) => new(
        city, district, new HallSeekWhen(HallSeekDays.Tuesday | HallSeekDays.Thursday, HallSeekPartsOfDay.None, new TimeOnly(19, 0)),
        HallSeekDuration.OneAndHalfHours, 40_000, 12, [], "yoga");

    private void Use(params PublicHallDemandCard[] cards)
    {
        this.AddAuthorization();
        Services.AddSingleton(Cities);
        Services.AddSingleton(Catalogue);
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.LeasingSeekHall));
        Services.AddSingleton<IPublicHallDemandClient>(new FakeDemand(cards));
    }

    [Fact]
    public void ThePage_DrawsACardPerRequestOfTheFirstCity_WithNoName_AndAGuestsKeyLeadsToActivation()
    {
        Use(Card("kyiv", "podil"), Card("kyiv", "obolon"), Card("lviv", null));

        var cut = Render<HallDemandPublicPage>();

        Assert.Equal(2, cut.FindAll("[data-testid=hall-demand-card]").Count);
        var text = cut.Find("[data-testid=hall-demand-card]").TextContent;
        Assert.Contains("Поділ", text);
        Assert.Equal("/activate", cut.FindAll("[data-testid=hall-demand-offer]")[0].GetAttribute("href"));
        Assert.Equal(2, cut.FindAll("nav.hdp-chips").Count);
    }

    // #12375 — board HallDemandPublic: «sign-in as a space». An administrator of a space is signed in as the space too, not only its owner.
    [Fact]
    public void ASpaceAdministratorsKey_LeadsToTheSpacesHallRequests()
    {
        Services.AddSingleton(Cities);
        Services.AddSingleton(Catalogue);
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.LeasingSeekHall));
        Services.AddSingleton<IPublicHallDemandClient>(new FakeDemand(Card("kyiv", "podil")));
        var auth = this.AddAuthorization();
        auth.SetAuthorized("admin");
        auth.SetPolicies(FlowOS.Web.Security.AuthorizationPolicies.StudioStaff);

        var cut = Render<HallDemandPublicPage>();

        Assert.Equal("/me/feed?group=studio&view=halls", cut.Find("[data-testid=hall-demand-offer]").GetAttribute("href"));
    }

    [Fact]
    public void TheDistrictChip_NarrowsTheCards()
    {
        Use(Card("kyiv", "podil"), Card("kyiv", "obolon"));
        var nav = Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>();
        nav.NavigateTo(Microsoft.AspNetCore.WebUtilities.QueryHelpers.AddQueryString(nav.Uri, "district", "obolon"));

        var cut = Render<HallDemandPublicPage>();

        Assert.Single(cut.FindAll("[data-testid=hall-demand-card]"));
    }

    [Fact]
    public void ThePage_WithNoRequest_SaysSo_AndStillOffersToRentOutAHall()
    {
        Use();

        var cut = Render<HallDemandPublicPage>();

        Assert.Single(cut.FindAll("[data-testid=hall-demand-empty]"));
        Assert.Empty(cut.FindAll("[data-testid=hall-demand-card]"));
        Assert.Equal("/activate", cut.Find(".hdp-key").GetAttribute("href"));
    }
}
