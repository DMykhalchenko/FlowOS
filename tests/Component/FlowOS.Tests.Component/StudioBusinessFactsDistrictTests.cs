// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Web.SEO;
using Xunit;

namespace FlowOS.Tests.Component;

// #10213 — a stored district reaches a public page only while it is on the list of the city the address names now.
public sealed class StudioBusinessFactsDistrictTests
{
    private static readonly JsonCityReference Cities = JsonCityReference.FromJson("""
        { "version": "v1", "cities": [
          { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [],
            "districts": [ { "slug": "podil", "nameUk": "Поділ", "locativeUk": "на Подолі" } ] },
          { "slug": "lviv", "nameUk": "Львів", "locativeUk": "у Львові", "aliases": [] } ] }
        """);

    private static readonly DateTimeOffset Now = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    private static Tenant Space(string locality, string? district)
    {
        var tenant = Tenant.Create(TenantId.New(), "Синтез", "syntez");
        tenant.ChangeAddress("owner@studio.com", "вул. Юрківська, 28", locality, null, null, Now);
        tenant.ChangeDistrict("owner@studio.com", district, Now);
        return tenant;
    }

    [Fact]
    public void ADistrictOfTheAddressesCity_IsRead() =>
        Assert.Equal("Поділ", StudioBusinessFacts.DistrictOf(Space("м. Київ", "podil"), Cities)?.NameUk);

    [Theory]
    [InlineData("Львів", "podil")]
    [InlineData("Плоське", "podil")]
    [InlineData("Київ", null)]
    public void AStaleOrMissingDistrict_IsNotRead(string locality, string? district) =>
        Assert.Null(StudioBusinessFacts.DistrictOf(Space(locality, district), Cities));

    [Fact]
    public void WithNoCityReference_NothingIsRead() =>
        Assert.Null(StudioBusinessFacts.DistrictOf(Space("Київ", "podil"), null));
}
