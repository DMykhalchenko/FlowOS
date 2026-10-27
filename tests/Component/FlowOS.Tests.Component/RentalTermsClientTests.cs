// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using FlowOS.Web.Leasing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #8126 — the Web client behind premises wizard step 5: a save carries the form to SetRentalTerms and reads the row back, the quota row reads limit and
// used, and every call resolves its handlers from a child scope. Through the real handlers and repository (in memory — the studio lock is a no-op there).
public sealed class RentalTermsClientTests : IDisposable
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly Guid Hall = Guid.NewGuid();
    private static readonly Guid SecondHall = Guid.NewGuid();

    private readonly ServiceProvider _services;
    private readonly string _database = Guid.NewGuid().ToString();
    private int? _limit = 1;
    private int? _newStudioLimit = 1;

    public RentalTermsClientTests()
    {
        var plan = Substitute.For<IPlanQuotaQuery>();
        plan.LimitAsync(Arg.Any<TenantId>(), QuotaKind.RentableHalls, Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(_limit));
        plan.NewStudioLimit(QuotaKind.RentableHalls).Returns(_ => _newStudioLimit);
        var halls = Substitute.For<IStudioHallDirectory>();
        halls.ListHallIdsAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Guid>>([Hall, SecondHall]));

        _services = new ServiceCollection()
            .AddDbContext<LeasingDbContext>(o => o.UseInMemoryDatabase(_database))
            .AddScoped<IRentalTermsRepository, RentalTermsRepository>()
            .AddSingleton(plan)
            .AddSingleton(halls)
            .AddSingleton(TimeProvider.System)
            .AddScoped<SetRentalTermsHandler>()
            .AddScoped<GetRentalTermsHandler>()
            .AddScoped<GetRentableHallQuotaHandler>()
            .AddScoped<GetNewSpaceRentableHallQuotaHandler>()
            .AddScoped<GetRentableHallIdsHandler>()
            .BuildServiceProvider();
    }

    public void Dispose() => _services.Dispose();

    private RentalTermsClient Client() => new(_services.GetRequiredService<IServiceScopeFactory>());

    private static RentalTermsForm Input(Guid? hall, bool rentable = true, string confirmation = "Manual") => new(
        hall, 35_000, 45_000, new TimeOnly(18, 0), 22 * 60, true, confirmation, 24, [],
        [new RentalDaySpanDto(DayOfWeek.Monday, 8 * 60, 22 * 60)], rentable);

    [Fact]
    public async Task ASave_IsReadBackAsTheStoreHoldsIt()
    {
        var saved = await Client().SaveAsync(Studio, Input(Hall), CancellationToken.None);

        Assert.True(saved.IsOwnRow);
        Assert.Equal(35_000, saved.HourPriceKopecks);
        Assert.Equal(45_000, saved.EveningPriceKopecks);
        Assert.True(saved.WeekendAllDayEvening);
        Assert.Equal("Manual", saved.Confirmation);
        var day = Assert.Single(saved.Hours);
        Assert.Equal((DayOfWeek.Monday, 480, 1320), (day.Day, day.FromMinutes, day.ToMinutes));
        var again = await Client().GetAsync(Studio, Hall, CancellationToken.None);
        Assert.NotNull(again);
        Assert.Equal((saved.HallId, saved.HourPriceKopecks, saved.EveningToMinutes, saved.IsRentable), (again.HallId, again.HourPriceKopecks, again.EveningToMinutes, again.IsRentable));
        Assert.Equal(saved.Hours, again.Hours);
    }

    [Fact]
    public async Task AnUnknownConfirmation_IsATypedRefusal_AndSavesNothing()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Client().SaveAsync(Studio, Input(Hall, confirmation: "Sometimes"), CancellationToken.None));

        Assert.Equal("rental_terms.confirmation_invalid", ex.Message);
        Assert.Null(await Client().GetAsync(Studio, Hall, CancellationToken.None));
    }

    [Fact]
    public async Task TheQuotaRow_ReadsLimitAndUsed_AndASecondRentableHallAtTheLimitIsRefused()
    {
        _limit = 1;
        Assert.Equal(new RentableHallQuotaDto(1, 0), await Client().GetQuotaAsync(Studio, CancellationToken.None));

        await Client().SaveAsync(Studio, Input(Hall), CancellationToken.None);
        Assert.Equal(new RentableHallQuotaDto(1, 1), await Client().GetQuotaAsync(Studio, CancellationToken.None));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Client().SaveAsync(Studio, Input(SecondHall), CancellationToken.None));
        Assert.Equal("platform.quota_exceeded.rentable_halls", ex.Message);
    }

    [Fact]
    public async Task TheRentableHalls_AreTheOnesTheQuotaRowCounts_OldestFirst()
    {
        Assert.Empty(await Client().GetRentableHallIdsAsync(Studio, CancellationToken.None));

        await Client().SaveAsync(Studio, Input(SecondHall), CancellationToken.None);

        Assert.Equal([SecondHall], await Client().GetRentableHallIdsAsync(Studio, CancellationToken.None));
    }

    [Fact]
    public async Task TheNewSpaceQuotaRow_IsThePlansStartingLimit_WithNoHalls_WhateverTheSignedInStudioHas()
    {
        _newStudioLimit = 1;
        _limit = null;
        await Client().SaveAsync(Studio, Input(Hall), CancellationToken.None);

        Assert.Equal(new RentableHallQuotaDto(1, 0), await Client().GetNewSpaceQuotaAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AProStudio_HasNoLimitOnTheRow()
    {
        _limit = null;

        Assert.Null((await Client().GetQuotaAsync(Studio, CancellationToken.None)).Limit);
    }

    [Fact]
    public async Task AnotherStudiosHall_IsRefused()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Client().SaveAsync(Studio, Input(Guid.NewGuid()), CancellationToken.None));

        Assert.Equal("schedule.hall_not_found", ex.Message);
    }
}
