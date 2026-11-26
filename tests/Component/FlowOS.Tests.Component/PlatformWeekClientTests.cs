// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Web.Platform;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>#7553 — the weekly numbers the Platform module owns: the SMS sum is an estimate from the CONFIGURED price, and the
/// new-accounts count is unknown (never a smaller number) while the window is not covered by stamped registrations.</summary>
public sealed class PlatformWeekClientTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Sms_IsCountTimesTheConfiguredPrice()
    {
        var sms = Substitute.For<IPlatformAdminSmsRepository>();
        sms.CountIssuedAsync(default, default, default).ReturnsForAnyArgs(1870);

        var section = await ClientWith(sms: sms, price: 1.26m).GetSmsAsync(CancellationToken.None);

        Assert.True(section.Known);
        Assert.Equal(2356m, section.Value!.Estimate.EstimatedUah);
        Assert.Equal(1.26m, section.Value.Estimate.PricePerCodeUah);
    }

    [Fact]
    public async Task Sms_AChangedPrice_ChangesTheSum()
    {
        var sms = Substitute.For<IPlatformAdminSmsRepository>();
        sms.CountIssuedAsync(default, default, default).ReturnsForAnyArgs(100);

        var section = await ClientWith(sms: sms, price: 2m).GetSmsAsync(CancellationToken.None);

        Assert.Equal(200m, section.Value!.Estimate.EstimatedUah);
    }

    [Fact]
    public async Task Sms_AFailedRead_IsUnknown_NotZero()
    {
        var sms = Substitute.For<IPlatformAdminSmsRepository>();
        sms.CountIssuedAsync(default, default, default).ReturnsForAnyArgs<int>(_ => throw new InvalidOperationException("db"));

        var section = await ClientWith(sms: sms).GetSmsAsync(CancellationToken.None);

        Assert.False(section.Known);
    }

    [Fact]
    public async Task NewAccounts_WhileTheFirstStampIsInsideTheWindow_AreUnknown()
    {
        var accounts = Substitute.For<IPlatformAdminAccountsRepository>();
        accounts.CountRegisteredAsync(default, default, default)
            .ReturnsForAnyArgs(new NewAccountCounts(4, 1, Now.AddDays(-2)));

        var section = await ClientWith(accounts: accounts).GetNewAccountsAsync(CancellationToken.None);

        Assert.False(section.Known);
    }

    [Fact]
    public async Task NewAccounts_OnceAFullWeekIsStamped_AreTheCounts()
    {
        var accounts = Substitute.For<IPlatformAdminAccountsRepository>();
        accounts.CountRegisteredAsync(default, default, default)
            .ReturnsForAnyArgs(new NewAccountCounts(214, 61, Now.AddDays(-20)));

        var section = await ClientWith(accounts: accounts).GetNewAccountsAsync(CancellationToken.None);

        Assert.True(section.Known);
        Assert.Equal(214, section.Value!.Total);
        Assert.Equal(61, section.Value.WithoutPhone);
    }

    [Fact]
    public async Task NewAccounts_ReadTheLastSevenDays()
    {
        var accounts = Substitute.For<IPlatformAdminAccountsRepository>();
        accounts.CountRegisteredAsync(default, default, default)
            .ReturnsForAnyArgs(new NewAccountCounts(0, 0, Now.AddDays(-20)));

        await ClientWith(accounts: accounts).GetNewAccountsAsync(CancellationToken.None);

        await accounts.Received(1).CountRegisteredAsync(Now.AddDays(-7), Now, Arg.Any<CancellationToken>());
    }

    private static PlatformWeekClient ClientWith(
        IPlatformAdminSmsRepository? sms = null, IPlatformAdminAccountsRepository? accounts = null, decimal price = 1.26m)
    {
        var services = new ServiceCollection();
        services.AddSingleton(sms ?? Substitute.For<IPlatformAdminSmsRepository>());
        services.AddSingleton(accounts ?? Substitute.For<IPlatformAdminAccountsRepository>());
        var priceSource = Substitute.For<ISmsPriceSource>();
        priceSource.PricePerCodeUah.Returns(price);
        services.AddSingleton(priceSource);
        services.AddScoped<GetSmsSpendForOperatorHandler>();
        services.AddScoped<GetNewAccountCountsHandler>();
        var provider = services.BuildServiceProvider();
        return new PlatformWeekClient(
            provider.GetRequiredService<IServiceScopeFactory>(), new FixedTime(Now), NullLogger<PlatformWeekClient>.Instance);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
