// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Application.PlatformAdmin.Connections;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// Board PlatformIntegrations, the SMS row: «баланс ≈ N днів» = balance ÷ the average daily spend of the last seven days (owner 2026-12-11).
public sealed class SmsRunwayTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void From_DividesTheBalanceByTheAverageDailySpend_RoundingDown()
    {
        // 70 codes in 7 days at 1.50 ₴ = 15 ₴ a day; 280 ₴ lasts 18.67 days, said as 18.
        var runway = SmsRunway.From(280m, 70, 1.50m);

        Assert.Equal(new SmsRunway(280m, 18), runway);
    }

    // net11 rounds double → decimal differently (#11834): the only such conversion beside money is the window's TotalDays, pinned at the floor's edge.
    [Theory]
    [InlineData("285.00", 19)]
    [InlineData("284.99", 18)]
    public void From_AtAWholeDayOfSpend_IsExact(string balance, int days)
    {
        var runway = SmsRunway.From(decimal.Parse(balance, CultureInfo.InvariantCulture), 70, 1.50m);

        Assert.Equal(days, runway.DaysLeft);
    }

    [Theory]
    [InlineData(0, 1.5)]
    [InlineData(70, null)]
    [InlineData(70, 0.0)]
    public void From_GivesNoDays_WhenNothingWasSpentOrNoPriceIsKnown(int issued, double? price)
    {
        var runway = SmsRunway.From(280m, issued, (decimal?)price);

        Assert.Equal(new SmsRunway(280m, null), runway);
    }

    [Fact]
    public void From_AnEmptyBalance_IsZeroDays()
    {
        Assert.Equal(0, SmsRunway.From(0m, 70, 1.5m).DaysLeft);
    }

    [Fact]
    public async Task Handler_CountsTheLastSevenDays_AndUsesTheHeldBalance()
    {
        var reader = new FakeBalance(new ConnectionCheckResult(ConnectionCheckOutcome.Ok, 280m));
        var sms = new CountingSms(70);
        var handler = new GetSmsRunwayForOperatorHandler(reader, sms);

        var runway = await handler.HandleAsync(new GetSmsRunwayForOperatorQuery(TestOperator.Context, Now, 1.5m), CancellationToken.None);

        Assert.Equal(new SmsRunway(280m, 18), runway);
        Assert.Equal((Now.AddDays(-7), Now), sms.Window);
        Assert.Equal(GetSmsRunwayForOperatorHandler.BalanceMaxAge, reader.AskedMaxAge);
    }

    [Fact]
    public async Task Handler_IsUnknown_WhenNoSmsKeyIsConfigured()
    {
        var handler = new GetSmsRunwayForOperatorHandler(new FakeBalance(new ConnectionCheckResult(ConnectionCheckOutcome.NotConfigured)), new CountingSms(70));

        var runway = await handler.HandleAsync(new GetSmsRunwayForOperatorQuery(TestOperator.Context, Now, 1.5m), CancellationToken.None);

        Assert.Equal(SmsRunway.Unknown, runway);
        Assert.False(runway.Failed);
    }

    // #12605: a provider that was asked and gave no balance is «could not read», never the quiet «no key» answer.
    [Theory]
    [InlineData(ConnectionCheckOutcome.Refused)]
    [InlineData(ConnectionCheckOutcome.Failing)]
    [InlineData(ConnectionCheckOutcome.Unreachable)]
    public async Task Handler_IsUnavailable_WhenTheProviderWasAskedAndGaveNoBalance(ConnectionCheckOutcome outcome)
    {
        var handler = new GetSmsRunwayForOperatorHandler(new FakeBalance(new ConnectionCheckResult(outcome)), new CountingSms(70));

        var runway = await handler.HandleAsync(new GetSmsRunwayForOperatorQuery(TestOperator.Context, Now, 1.5m), CancellationToken.None);

        Assert.True(runway.Failed);
        Assert.Null(runway.Balance);
    }

    private sealed class FakeBalance(ConnectionCheckResult answer) : ISmsBalanceReader
    {
        public TimeSpan? AskedMaxAge { get; private set; }

        public Task<ConnectionCheckResult> ReadAsync(TimeSpan maxAge, CancellationToken cancellationToken)
        {
            AskedMaxAge = maxAge;
            return Task.FromResult(answer);
        }
    }

    private sealed class CountingSms(int count) : IPlatformAdminSmsRepository
    {
        public (DateTimeOffset From, DateTimeOffset To)? Window { get; private set; }

        public Task<int> CountIssuedAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
        {
            Window = (fromUtc, toUtc);
            return Task.FromResult(count);
        }

        public Task<DateTimeOffset?> LastIssuedAtAsync(CancellationToken cancellationToken) => Task.FromResult<DateTimeOffset?>(null);
    }
}
