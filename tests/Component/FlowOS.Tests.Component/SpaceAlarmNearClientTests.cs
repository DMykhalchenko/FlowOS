// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AirAlarm;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #10378 — which spaces on a page have something nearby in an alarm: the region reads yellow or partial, the space did not choose the hand, and the region is NOT red.
public sealed class SpaceAlarmNearClientTests
{
    private readonly Dictionary<Guid, Tenant> _tenants = [];
    private readonly HashSet<TenantId> _manual = [];
    private ActiveAlarmState _state = ActiveAlarmState.None;
    private bool _flag = true;
    private bool _stateThrows;

    private Tenant Space(string? locality)
    {
        var tenant = Tenant.Create(TenantId.New(), "Prostir", "prostir-" + Guid.NewGuid().ToString("N")[..6]);
        tenant.ChangeAddress("owner", "вул. Тестова, 1", locality, null, null, new DateTimeOffset(2099, 6, 1, 9, 0, 0, TimeSpan.Zero));
        _tenants[tenant.Id.Value] = tenant;
        return tenant;
    }

    private SpaceAlarmNearClient Client()
    {
        var flags = Substitute.For<IReleaseFlagGate>();
        flags.IsEnabled(ReleaseFlags.IntegrationsAirAlarmSource).Returns(_flag);
        var states = Substitute.For<IAlarmStateReader>();
        states.ReadAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(_ => _stateThrows
            ? throw new InvalidOperationException("db down")
            : Task.FromResult(_state));
        var sources = Substitute.For<ISpaceAlarmSourceRepository>();
        sources.ListManualAsync(Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlySet<TenantId>>(_manual));
        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(call => _tenants.GetValueOrDefault(call.ArgAt<TenantId>(0).Value));

        var services = new ServiceCollection();
        services.AddSingleton(flags);
        services.AddSingleton(states);
        services.AddSingleton(sources);
        services.AddSingleton(tenants);
        services.AddSingleton(Options.Create(new FlowOS.Modules.Integrations.Infrastructure.AirAlarm.AirAlarmOptions()));
        services.AddSingleton(ShippedCities());
        return new SpaceAlarmNearClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), NullLogger<SpaceAlarmNearClient>.Instance);
    }

    private static FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference ShippedCities()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "config", "catalogues", "cities.json")))
            dir = Path.GetDirectoryName(dir);
        return FlowOS.Modules.Platform.Infrastructure.Catalogue.JsonCityReference.FromJson(File.ReadAllText(Path.Combine(dir!, "config", "catalogues", "cities.json")));
    }

    private void Yellow(params string[] uids) => _state = _state with { YellowRegions = uids.ToHashSet() };

    private void Red(params string[] uids) => _state = _state with { RedRegions = uids.ToHashSet() };

    [Fact]
    public async Task ASpaceWhoseRegionReadsYellowOrPartial_GetsTheRegionInTheGenitive()
    {
        var kyiv = Space("Київ");
        var lviv = Space("Львів");
        Yellow("31", "27");

        var result = await Client().ReadAsync([kyiv.Id.Value, lviv.Id.Value], default);

        Assert.Equal("Києва", result[kyiv.Id.Value]);
        Assert.Equal("Львівської області", result[lviv.Id.Value]);
    }

    [Fact]
    public async Task OnlyTheSpacesOfTheYellowRegion_AreOnTheLine()
    {
        var kyiv = Space("Київ");
        var lviv = Space("Львів");
        Yellow("27");

        var result = await Client().ReadAsync([kyiv.Id.Value, lviv.Id.Value], default);

        Assert.Equal([lviv.Id.Value], result.Keys);
    }

    [Fact]
    public async Task ARegionThatIsRedIsAnAlarm_NotAYellowLine()
    {
        var kyiv = Space("Київ");
        Yellow("31");
        Red("31");

        Assert.Empty(await Client().ReadAsync([kyiv.Id.Value], default));
    }

    [Fact]
    public async Task ASpaceOnTheHand_HasNoYellowLine_TheMapIsNotItsOwn()
    {
        var kyiv = Space("Київ");
        _manual.Add(kyiv.Id);
        Yellow("31");

        Assert.Empty(await Client().ReadAsync([kyiv.Id.Value], default));
    }

    [Fact]
    public async Task ASpaceWithNoRegionOnTheMap_AndAnUnknownSpace_HaveNoLine()
    {
        var mukachevo = Space("Мукачево");
        Yellow("31", "27", "14", "11");

        Assert.Empty(await Client().ReadAsync([mukachevo.Id.Value, Guid.NewGuid()], default));
    }

    [Fact]
    public async Task KyivOblastIsNotKyivCity()
    {
        var kyiv = Space("Київ");
        Yellow("14");

        Assert.Empty(await Client().ReadAsync([kyiv.Id.Value], default));
    }

    [Fact]
    public async Task WithTheFlagOff_OrNoSpaces_OrNoYellowAnywhere_NothingIsRead()
    {
        var kyiv = Space("Київ");
        Yellow("31");
        _flag = false;
        Assert.Empty(await Client().ReadAsync([kyiv.Id.Value], default));

        _flag = true;
        Assert.Empty(await Client().ReadAsync([], default));

        _state = ActiveAlarmState.None;
        Assert.Empty(await Client().ReadAsync([kyiv.Id.Value], default));
    }

    [Fact]
    public async Task AFailingRead_IsNoLine_NotAPageThatDoesNotOpen()
    {
        var kyiv = Space("Київ");
        _stateThrows = true;

        Assert.Empty(await Client().ReadAsync([kyiv.Id.Value], default));
    }
}
