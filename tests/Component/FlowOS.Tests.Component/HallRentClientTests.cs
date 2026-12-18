// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Leasing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #13162 (D16-S7, D16-M9) — turning hourly rent on and off for a hall that already exists: the tariff quota (D16-M7) is checked on this path, the first
// turn-on in a space with no rules writes the wizard's defaults as the studio's row, and a space in «Свій розклад» becomes «Обидва». Through the real
// handlers and repository (in memory); the tenant is a real aggregate behind a substituted store.
public sealed class HallRentClientTests : IDisposable
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly Guid Hall = Guid.NewGuid();
    private static readonly Guid SecondHall = Guid.NewGuid();

    private readonly ServiceProvider _services;
    private readonly string _database = Guid.NewGuid().ToString();
    private readonly Tenant _tenant = Tenant.Create(Studio, "Studio", "studio-" + Guid.NewGuid().ToString("N")[..8]);
    private int? _limit = 1;

    public HallRentClientTests()
    {
        var plan = Substitute.For<IPlanQuotaQuery>();
        plan.LimitAsync(Arg.Any<TenantId>(), QuotaKind.RentableHalls, Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(_limit));
        var halls = Substitute.For<IStudioHallDirectory>();
        halls.ListHallIdsAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Guid>>([Hall, SecondHall]));
        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindAsync(Studio, Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<Tenant?>(_tenant));

        _services = new ServiceCollection()
            .AddDbContext<LeasingDbContext>(o => o.UseInMemoryDatabase(_database))
            .AddScoped<IRentalTermsRepository, RentalTermsRepository>()
            .AddSingleton(plan)
            .AddSingleton(halls)
            .AddSingleton(tenants)
            .AddSingleton(TimeProvider.System)
            .AddScoped<SetRentalTermsHandler>()
            .AddScoped<GetRentalTermsHandler>()
            .AddScoped<GetRentableHallQuotaHandler>()
            .AddScoped<GetRentableHallIdsHandler>()
            .AddScoped<GetPremisesProfileHandler>()
            .AddScoped<SetPremisesProfileHandler>()
            .BuildServiceProvider();
    }

    public void Dispose() => _services.Dispose();

    private HallRentClient Client() => new(_services.GetRequiredService<IServiceScopeFactory>());

    private Task TurnOn(Guid hall, long hour = 30_000, long evening = 40_000) =>
        Client().SaveAsync(Studio, hall, rentable: true, hour, evening, CancellationToken.None);

    [Fact]
    public async Task AHallThatWasNeverForRent_ReadsAsOff_WithNoPrices()
    {
        var state = await Client().GetAsync(Studio, Hall, CancellationToken.None);

        Assert.False(state.IsRentable);
        Assert.Equal((0, 0), (state.HourKopecks, state.EveningKopecks));
        Assert.False(state.StudioHasRules);
    }

    [Fact]
    public async Task TheFirstTurnOn_WritesTheWizardsDefaultsAsTheStudiosRow_AndTheHallsOwnPrices()
    {
        await TurnOn(Hall);

        var state = await Client().GetAsync(Studio, Hall, CancellationToken.None);
        Assert.True(state.IsRentable);
        Assert.Equal((30_000, 40_000), (state.HourKopecks, state.EveningKopecks));
        Assert.True(state.StudioHasRules);
        var studio = await _services.GetRequiredService<GetRentalTermsHandler>()
            .HandleAsync(new GetRentalTermsQuery(Studio, null), CancellationToken.None);
        Assert.NotNull(studio);
        Assert.False(studio.IsRentable);
        Assert.Equal("Manual", studio.Confirmation);
        Assert.Equal(24, studio.FreeCancelHours);
        Assert.Equal(7, studio.Hours.Count);
        Assert.All(studio.Hours, d => Assert.Equal((8 * 60, 22 * 60), (d.FromMinutes, d.ToMinutes)));
        Assert.Equal([Hall], state.RentableHallIds);
    }

    [Fact]
    public async Task TurningOn_ASecondHall_AtTheLimit_IsRefused_AndLeavesTheModeAlone()
    {
        _tenant.SetPremisesProfile(PremisesKind.Studio, OperatingMode.OwnSchedule);
        _limit = 1;
        await TurnOn(Hall);
        _tenant.SetPremisesProfile(PremisesKind.Studio, OperatingMode.OwnSchedule);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => TurnOn(SecondHall));

        Assert.Equal("platform.quota_exceeded.rentable_halls", ex.Message);
        Assert.False((await Client().GetAsync(Studio, SecondHall, CancellationToken.None)).IsRentable);
        Assert.Equal(OperatingMode.OwnSchedule, _tenant.OperatingMode);
    }

    [Fact]
    public async Task WithProTheLimitIsGone_AndASecondHallIsAccepted()
    {
        _limit = null;
        await TurnOn(Hall);
        await TurnOn(SecondHall);

        var state = await Client().GetAsync(Studio, Hall, CancellationToken.None);
        Assert.Null(state.Limit);
        Assert.Equal(2, state.RentableHallIds.Count);
    }

    [Theory]
    [InlineData(OperatingMode.OwnSchedule, OperatingMode.Both)]
    [InlineData(OperatingMode.Rental, OperatingMode.Rental)]
    [InlineData(OperatingMode.Both, OperatingMode.Both)]
    public async Task TurningOn_MovesOnlyASpaceInOwnScheduleToBoth(OperatingMode before, OperatingMode after)
    {
        _tenant.SetPremisesProfile(PremisesKind.Coworking, before);

        await TurnOn(Hall);

        Assert.Equal(after, _tenant.OperatingMode);
        Assert.Equal(PremisesKind.Coworking, _tenant.PremisesKind);
    }

    [Fact]
    public async Task TurningOff_ChangesNoMode_AndKeepsTheHallsPrices()
    {
        _tenant.SetPremisesProfile(PremisesKind.Studio, OperatingMode.OwnSchedule);
        await TurnOn(Hall);
        Assert.Equal(OperatingMode.Both, _tenant.OperatingMode);

        await Client().SaveAsync(Studio, Hall, rentable: false, 0, 0, CancellationToken.None);

        var state = await Client().GetAsync(Studio, Hall, CancellationToken.None);
        Assert.False(state.IsRentable);
        Assert.Equal((30_000, 40_000), (state.HourKopecks, state.EveningKopecks));
        Assert.Equal(OperatingMode.Both, _tenant.OperatingMode);
        Assert.Empty(state.RentableHallIds);
    }

    [Fact]
    public async Task TurningOff_AHallThatNeverHadRent_WritesNothing()
    {
        await Client().SaveAsync(Studio, Hall, rentable: false, 0, 0, CancellationToken.None);

        Assert.False((await Client().GetAsync(Studio, Hall, CancellationToken.None)).StudioHasRules);
    }

    [Fact]
    public async Task APriceChange_OnAHallAlreadyForRent_KeepsItOnAndTheStudiosRulesAsTheyWere()
    {
        await TurnOn(Hall);

        await TurnOn(Hall, hour: 35_000, evening: 35_000);

        var state = await Client().GetAsync(Studio, Hall, CancellationToken.None);
        Assert.True(state.IsRentable);
        Assert.Equal((35_000, 35_000), (state.HourKopecks, state.EveningKopecks));
    }
}
