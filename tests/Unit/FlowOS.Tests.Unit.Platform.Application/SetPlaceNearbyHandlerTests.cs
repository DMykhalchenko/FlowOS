// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Places;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public sealed class SetPlaceNearbyHandlerTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly TenantId OtherTenant = new(Guid.NewGuid());

    private static (SetPlaceNearbyHandler Set, GetPlaceNearbyHandler Get, FakePlaceCharacteristicsRepository Repo) Create()
    {
        var repo = new FakePlaceCharacteristicsRepository();
        return (new SetPlaceNearbyHandler(repo), new GetPlaceNearbyHandler(repo), repo);
    }

    private static Task<PlaceNearbyDto> Set(SetPlaceNearbyHandler h, TenantId tenant, params PlaceNearbyItemDto[] rows) =>
        h.HandleAsync(new SetPlaceNearbyCommand(tenant, rows, "owner"), CancellationToken.None);

    private static PlaceNearbyItemDto Row(string kind, int? metres, string? place) => new(kind, metres, place);

    [Fact]
    public async Task TheRows_AreStored_AndReadBackByName()
    {
        var (set, get, _) = Create();

        await Set(set, Tenant, Row("Metro", 400, null), Row("Shelter", null, "InYard"));
        var read = await get.HandleAsync(new GetPlaceNearbyQuery(Tenant), CancellationToken.None);

        Assert.Equal(2, read.Nearby.Count);
        Assert.Contains(read.Nearby, n => n is { Kind: "Metro", Metres: 400, Place: null });
        Assert.Contains(read.Nearby, n => n is { Kind: "Shelter", Metres: null, Place: "InYard" });
    }

    [Fact]
    public async Task ATenantThatNeverDeclared_ReadsAsEmpty()
    {
        var (_, get, _) = Create();

        Assert.Empty((await get.HandleAsync(new GetPlaceNearbyQuery(Tenant), CancellationToken.None)).Nearby);
    }

    [Fact]
    public async Task OneTenantsRows_AreNeverReadByAnother()
    {
        var (set, get, _) = Create();
        await Set(set, Tenant, Row("Metro", 400, null));

        Assert.Empty((await get.HandleAsync(new GetPlaceNearbyQuery(OtherTenant), CancellationToken.None)).Nearby);
    }

    [Theory]
    [InlineData("Parking", "place.nearby_kind_invalid")]
    [InlineData("metro", "place.nearby_kind_invalid")]
    [InlineData("", "place.nearby_kind_invalid")]
    public async Task AnUnknownKindName_IsATypedRefusal_NotAnEnumParseException(string kind, string code)
    {
        var (set, _, _) = Create();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Set(set, Tenant, Row(kind, 400, null)));

        Assert.Equal(code, ex.Message);
    }

    [Fact]
    public async Task ANullElement_IsATypedRefusal_NotANullReference()
    {
        var (set, _, _) = Create();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Set(set, Tenant, [null!]));

        Assert.Equal("place.nearby_kind_invalid", ex.Message);
    }

    [Fact]
    public async Task AnUnknownPlaceName_IsATypedRefusal()
    {
        var (set, _, _) = Create();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Set(set, Tenant, Row("Shelter", null, "OnTheMoon")));

        Assert.Equal("place.nearby_place_invalid", ex.Message);
    }

    [Fact]
    public async Task ARefusedSet_LeavesWhatWasStored()
    {
        var (set, get, _) = Create();
        await Set(set, Tenant, Row("Metro", 400, null));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Set(set, Tenant, Row("Metro", 100, null), Row("Metro", 200, null)));

        Assert.Equal(400, Assert.Single((await get.HandleAsync(new GetPlaceNearbyQuery(Tenant), CancellationToken.None)).Nearby).Metres);
    }
}
