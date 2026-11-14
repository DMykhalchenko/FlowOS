// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Domain.Places;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public sealed class PowerOutageQueueHandlerTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly TenantId OtherTenant = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);

    private static (SetPlacePowerOutageQueueHandler Set, GetPlacePowerOutageHandler Get, FakePlaceCharacteristicsRepository Repo) Create()
    {
        var repo = new FakePlaceCharacteristicsRepository();
        return (new SetPlacePowerOutageQueueHandler(repo, TimeProvider.System), new GetPlacePowerOutageHandler(repo), repo);
    }

    [Fact]
    public async Task AQueueIsStored_AndReadBack()
    {
        var (set, get, _) = Create();

        await set.HandleAsync(new SetPlacePowerOutageQueueCommand(Tenant, "GPV3.1", "owner"), default);

        Assert.Equal("GPV3.1", (await get.HandleAsync(new GetPlacePowerOutageQuery(Tenant), default)).Queue);
    }

    [Fact]
    public async Task ATenantThatNeverDeclared_ReadsAsNoQueueAndNoGenerator()
    {
        var (_, get, _) = Create();

        Assert.Equal(new PlacePowerOutageDto(null, false), await get.HandleAsync(new GetPlacePowerOutageQuery(Tenant), default));
    }

    [Fact]
    public async Task OneStudiosQueue_IsNeverReadByAnother()
    {
        var (set, get, _) = Create();
        await set.HandleAsync(new SetPlacePowerOutageQueueCommand(Tenant, "GPV3.1", "owner"), default);

        Assert.Null((await get.HandleAsync(new GetPlacePowerOutageQuery(OtherTenant), default)).Queue);
    }

    [Fact]
    public async Task AClearedQueue_ReadsAsNone()
    {
        var (set, get, _) = Create();
        await set.HandleAsync(new SetPlacePowerOutageQueueCommand(Tenant, "GPV3.1", "owner"), default);

        await set.HandleAsync(new SetPlacePowerOutageQueueCommand(Tenant, null, "owner"), default);

        Assert.Null((await get.HandleAsync(new GetPlacePowerOutageQuery(Tenant), default)).Queue);
    }

    [Fact]
    public async Task ARefusedKey_IsATypedRefusal_AndNothingIsStored()
    {
        var (set, get, _) = Create();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            set.HandleAsync(new SetPlacePowerOutageQueueCommand(Tenant, "not a queue", "owner"), default));

        Assert.Equal("place.power_outage_queue_invalid", ex.Message);
        Assert.Null((await get.HandleAsync(new GetPlacePowerOutageQuery(Tenant), default)).Queue);
    }

    [Fact]
    public async Task ADeclaredGenerator_IsReported_BesideTheQueue()
    {
        var (set, get, repo) = Create();
        await set.HandleAsync(new SetPlacePowerOutageQueueCommand(Tenant, "GPV3.1", "owner"), default);
        (await repo.GetOrCreateAsync(Tenant, default)).SetAmenities([PlaceAmenity.Plain(GetPlacePowerOutageHandler.GeneratorAmenityKey)], [], "owner", Now);

        Assert.Equal(new PlacePowerOutageDto("GPV3.1", true), await get.HandleAsync(new GetPlacePowerOutageQuery(Tenant), default));
    }

    [Fact]
    public async Task OtherAmenities_AreNotAGenerator()
    {
        var (set, get, repo) = Create();
        await set.HandleAsync(new SetPlacePowerOutageQueueCommand(Tenant, "GPV3.1", "owner"), default);
        (await repo.GetOrCreateAsync(Tenant, default)).SetAmenities([PlaceAmenity.Plain("access.step_free")], [], "owner", Now);

        Assert.False((await get.HandleAsync(new GetPlacePowerOutageQuery(Tenant), default)).HasGenerator);
    }
}
