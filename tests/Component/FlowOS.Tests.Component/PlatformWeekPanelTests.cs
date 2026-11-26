// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Web.Components.Pages.Platform.Home;
using FlowOS.Web.Platform;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// «Тиждень у числах» (#7553, D34-O2): the assertions a screenshot cannot make — a number that could not be counted is not drawn as
/// a zero, the SMS sum is an estimate drawn with «≈», and nothing on the card names a person.
/// </summary>
public sealed class PlatformWeekPanelTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Anchor = new(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeWeekClient _week = new();

    public PlatformWeekPanelTests()
    {
        Services.AddSingleton<IPlatformWeekClient>(_week);
        Services.RemoveAll<TimeProvider>();
        Services.AddSingleton<TimeProvider>(new FixedTime(Anchor));
    }

    [Fact]
    public void ANumberThatCouldNotBeCounted_IsUnknown_NotZero_AndDoesNotHideItsNeighbours()
    {
        _week.Spaces = OperabilitySection<int>.Unknown();
        _week.Telegram = OperabilitySection<int>.Ok(640);

        var cut = Render<PlatformWeekPanel>();

        cut.WaitForAssertion(() => Assert.Contains("640", cut.Markup));
        var spaces = cut.FindAll(".pw-item")[0];
        Assert.Contains("pw-unknown", spaces.InnerHtml);
        Assert.DoesNotContain("pw-num", spaces.InnerHtml);
        Assert.DoesNotContain(">0<", spaces.InnerHtml);
    }

    [Fact]
    public void TheSmsSum_IsAnEstimate_DrawnWithTheConfiguredPrice()
    {
        _week.Sms = OperabilitySection<WeeklySmsFigure>.Ok(new WeeklySmsFigure(SmsSpendEstimate.From(1870, 1.26m)));

        var cut = Render<PlatformWeekPanel>();

        cut.WaitForAssertion(() => Assert.Contains("≈", cut.Markup));
        var sms = cut.FindAll(".pw-item")[3];
        Assert.Contains("≈", sms.TextContent);
        Assert.Contains("1.26", sms.TextContent.Replace(',', '.'));
    }

    [Fact]
    public void BookingsChange_IsDrawnOnlyWhenThePreviousWeekHadSome()
    {
        _week.Bookings = OperabilitySection<WeeklyBookings>.Ok(new WeeklyBookings(108, 100));
        var cut = Render<PlatformWeekPanel>();
        cut.WaitForAssertion(() => Assert.Contains("+8 %", cut.Markup));

        _week.Bookings = OperabilitySection<WeeklyBookings>.Ok(new WeeklyBookings(5, 0));
        var fromZero = Render<PlatformWeekPanel>();
        fromZero.WaitForAssertion(() => Assert.Contains("pw-num", fromZero.FindAll(".pw-item")[1].InnerHtml));
        Assert.DoesNotContain("pw-note", fromZero.FindAll(".pw-item")[1].InnerHtml);
    }

    [Fact]
    public void NoTrafficAtAll_HasNoDeliveryShare_NotAHundredPercent()
    {
        _week.Delivery = OperabilitySection<WeeklyDelivery>.Ok(new WeeklyDelivery(null, 0));

        var cut = Render<PlatformWeekPanel>();

        cut.WaitForAssertion(() => Assert.Contains("pw-unknown", cut.FindAll(".pw-item")[5].InnerHtml));
        Assert.DoesNotContain("100", cut.FindAll(".pw-item")[5].TextContent);
    }

    [Fact]
    public void TheCardCarriesSixFigures_AndNoRowNamesAPerson()
    {
        var cut = Render<PlatformWeekPanel>();

        cut.WaitForAssertion(() => Assert.Equal(6, cut.FindAll(".pw-item").Count));
        Assert.DoesNotContain("@", cut.Markup);
        Assert.DoesNotContain("+380", cut.Markup);
        Assert.Contains("pw-foot", cut.Markup);
    }

    [Fact]
    public void TheKicker_NamesTheSevenDaysTheNumbersCover()
    {
        var cut = Render<PlatformWeekPanel>();

        cut.WaitForAssertion(() => Assert.Contains("19", cut.Find(".pw-kicker").TextContent));
        Assert.Contains("26", cut.Find(".pw-kicker").TextContent);
    }

    [Fact]
    public void TheKicker_NamesTheDayInKyiv_NotTheDayInUtc()
    {
        Services.RemoveAll<TimeProvider>();
        Services.AddSingleton<TimeProvider>(new FixedTime(new DateTimeOffset(2026, 11, 25, 22, 30, 0, TimeSpan.Zero)));

        var cut = Render<PlatformWeekPanel>();

        // 22:30 UTC on the 25th is 00:30 on the 26th in Kyiv: the week ends on the 26th, and starts on the 19th.
        cut.WaitForAssertion(() => Assert.Contains("19", cut.Find(".pw-kicker").TextContent));
        Assert.Contains("26", cut.Find(".pw-kicker").TextContent);
        Assert.DoesNotContain("25", cut.Find(".pw-kicker").TextContent.Replace("2026", string.Empty));
    }

    internal sealed class FakeWeekClient : IPlatformWeekClient
    {
        public OperabilitySection<int> Spaces { get; set; } = OperabilitySection<int>.Ok(96);

        public OperabilitySection<WeeklyBookings> Bookings { get; set; } = OperabilitySection<WeeklyBookings>.Ok(new WeeklyBookings(3120, 2889));

        public OperabilitySection<WeeklyNewAccounts> Accounts { get; set; } = OperabilitySection<WeeklyNewAccounts>.Ok(new WeeklyNewAccounts(214, 61));

        public OperabilitySection<WeeklySmsFigure> Sms { get; set; } = OperabilitySection<WeeklySmsFigure>.Ok(new WeeklySmsFigure(SmsSpendEstimate.From(1870, 1.26m)));

        public OperabilitySection<int> Telegram { get; set; } = OperabilitySection<int>.Ok(640);

        public OperabilitySection<WeeklyDelivery> Delivery { get; set; } = OperabilitySection<WeeklyDelivery>.Ok(new WeeklyDelivery(0.992m, 24));

        public Task<OperabilitySection<int>> GetActiveSpacesAsync(CancellationToken cancellationToken) => Task.FromResult(Spaces);

        public Task<OperabilitySection<WeeklyBookings>> GetBookingsAsync(CancellationToken cancellationToken) => Task.FromResult(Bookings);

        public Task<OperabilitySection<WeeklyNewAccounts>> GetNewAccountsAsync(CancellationToken cancellationToken) => Task.FromResult(Accounts);

        public Task<OperabilitySection<WeeklySmsFigure>> GetSmsAsync(CancellationToken cancellationToken) => Task.FromResult(Sms);

        public Task<OperabilitySection<int>> GetTelegramCodesAsync(CancellationToken cancellationToken) => Task.FromResult(Telegram);

        public Task<OperabilitySection<WeeklyDelivery>> GetDeliveryAsync(CancellationToken cancellationToken) => Task.FromResult(Delivery);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
