// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public sealed class ChangeStudioDistrictHandlerTests
{
    private static readonly JsonCityReference Cities = JsonCityReference.FromJson("""
        { "version": "v1", "cities": [
          { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": ["Kyiv"],
            "districts": [ { "slug": "podil", "nameUk": "Поділ", "locativeUk": "на Подолі" } ] },
          { "slug": "lviv", "nameUk": "Львів", "locativeUk": "у Львові", "aliases": [] } ] }
        """);

    private static readonly DateTimeOffset Now = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    private static (ChangeStudioDistrictHandler Handler, Tenant Tenant) Arrange(string? locality)
    {
        var tenant = Tenant.Create(TenantId.New(), "Studio A", "studio-a");
        tenant.ChangeAddress("owner@studio.com", "вул. Юрківська, 28", locality, null, null, Now);
        var repository = Substitute.For<ITenantRepository>();
        repository.FindAsync(tenant.Id, Arg.Any<CancellationToken>()).Returns(tenant);
        return (new ChangeStudioDistrictHandler(repository, Cities, TimeProvider.System), tenant);
    }

    [Fact]
    public async Task ADistrictOfTheSpacesCity_IsStored()
    {
        var (handler, tenant) = Arrange("м. Київ");

        await handler.HandleAsync(new ChangeStudioDistrictCommand(tenant.Id, "owner@studio.com", "podil"), CancellationToken.None);

        Assert.Equal("podil", tenant.AddressDistrict);
    }

    [Theory]
    [InlineData("Київ", "pechersk")]
    [InlineData("Львів", "podil")]
    [InlineData("Плоське", "podil")]
    [InlineData(null, "podil")]
    public async Task ADistrictNotOnTheListOfTheSpacesCity_IsRefused(string? locality, string slug)
    {
        var (handler, tenant) = Arrange(locality);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new ChangeStudioDistrictCommand(tenant.Id, "owner@studio.com", slug), CancellationToken.None));

        Assert.Equal("tenant.district_not_in_city", error.Message);
        Assert.Null(tenant.AddressDistrict);
    }

    [Fact]
    public async Task Blank_ClearsTheDistrict_EvenWhenTheCityHasNoList()
    {
        var (handler, tenant) = Arrange("Львів");
        tenant.ChangeDistrict("owner@studio.com", "podil", Now);

        await handler.HandleAsync(new ChangeStudioDistrictCommand(tenant.Id, "owner@studio.com", null), CancellationToken.None);

        Assert.Null(tenant.AddressDistrict);
    }
}
