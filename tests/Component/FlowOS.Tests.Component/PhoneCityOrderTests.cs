using FlowOS.Web.Geo;
using Xunit;

namespace FlowOS.Tests.Component;

// #10923 (owner 19.11) — the order of the phone catalogue's city chips: the chosen city, then the city the guest chose before, then the proxy's IP city, then the catalogue's order. Only an order.
public sealed class PhoneCityOrderTests
{
    private static readonly string[] Cities = ["Дніпро", "Київ", "Львів", "Одеса"];

    [Fact]
    public void NoSources_KeepsTheCatalogueOrder() =>
        Assert.Equal(Cities, PhoneCityOrder.Order(Cities, null, null, null));

    [Fact]
    public void TheChosenCityLeads_ThenTheRememberedOne_ThenTheIpCity_ThenTheRest() =>
        Assert.Equal(["Одеса", "Львів", "Київ", "Дніпро"], PhoneCityOrder.Order(Cities, "Одеса", "Львів", "Kyiv"));

    [Theory]
    [InlineData("Kyiv", "Київ")]
    [InlineData("Kiev", "Київ")]
    [InlineData("odessa", "Одеса")]
    [InlineData("Львів", "Львів")]
    public void AnIpCityInEnglish_LeadsAsItsCatalogueName(string ip, string expected) =>
        Assert.Equal(expected, PhoneCityOrder.Order(Cities, null, null, ip)[0]);

    [Fact]
    public void ACityTheCatalogueDoesNotList_IsSkippedSilently_AndAddsNoChip() =>
        Assert.Equal(Cities, PhoneCityOrder.Order(Cities, null, "Atlantis", "Paris"));

    [Fact]
    public void TheSameCityFromTwoSources_LeadsOnce() =>
        Assert.Equal(["Київ", "Дніпро", "Львів", "Одеса"], PhoneCityOrder.Order(Cities, "Київ", "Kyiv", "Kiev"));
}
