using Bunit;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-282 items 3–4 (D28-C1/C2; boards SpaceBookCode, A11yCode) — the countdown and the words of the guest booking's code step.
public sealed class PhoneCodeResendTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = new(2026, 11, 16, 12, 0, 0, TimeSpan.Zero);

    private IRenderedComponent<PhoneCodeResend> RenderResend(DateTimeOffset? availableAt, Action? onResend = null, bool disabled = false)
    {
        Services.AddSingleton<TimeProvider>(new FixedClock(Now));
        return Render<PhoneCodeResend>(p => p
            .Add(c => c.AvailableAt, availableAt)
            .Add(c => c.Disabled, disabled)
            .Add(c => c.OnResend, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => onResend?.Invoke())));
    }

    [Fact]
    public void BeforeTheIntervalEnds_TheControlIsOff_AndSaysHowLongIsLeft()
    {
        var cut = RenderResend(Now.AddSeconds(42));

        Assert.True(cut.Find("button.pcr-btn").HasAttribute("disabled"));
        Assert.Equal("in 0:42", cut.Find(".pcr-timer").TextContent);
        Assert.Equal("true", cut.Find(".pcr-timer").GetAttribute("aria-hidden"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-5)]
    public void WithNothingToWaitFor_TheControlIsOn_AndPressingItAsksForANewCode(int? secondsFromNow)
    {
        var pressed = 0;
        var cut = RenderResend(secondsFromNow is { } s ? Now.AddSeconds(s) : null, () => pressed++);

        Assert.False(cut.Find("button.pcr-btn").HasAttribute("disabled"));
        Assert.Empty(cut.FindAll(".pcr-timer"));

        cut.Find("button.pcr-btn").Click();

        Assert.Equal(1, pressed);
    }

    [Fact]
    public void ASendInFlight_KeepsTheControlOff_WhateverTheClockSays()
    {
        var cut = RenderResend(availableAt: null, disabled: true);

        Assert.True(cut.Find("button.pcr-btn").HasAttribute("disabled"));
    }

    [Fact]
    public void TheCountdown_IsNotAnnouncedWhileItRuns()
    {
        var cut = RenderResend(Now.AddSeconds(42));

        Assert.Equal(string.Empty, cut.Find("[role=status]").TextContent);
    }
}

public sealed class PhoneCodeCopyTests
{
    private sealed class EchoLocalizer : IStringLocalizer
    {
        public LocalizedString this[string name] => new(name, name);

        public LocalizedString this[string name, params object[] arguments] => new(name, $"{name}:{string.Join(",", arguments)}");

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }

    [Theory]
    [InlineData(1, "Booking.Guest.Code.AttemptsOne")]
    [InlineData(2, "Booking.Guest.Code.AttemptsFew")]
    [InlineData(3, "Booking.Guest.Code.AttemptsFew")]
    [InlineData(5, "Booking.Guest.Code.AttemptsMany")]
    [InlineData(11, "Booking.Guest.Code.AttemptsMany")]
    [InlineData(21, "Booking.Guest.Code.AttemptsOne")]
    [InlineData(12, "Booking.Guest.Code.AttemptsMany")]
    public void AttemptsLeftText_FollowsTheUkrainianCountForm(int left, string key) =>
        Assert.Equal($"{key}:{left}", PhoneCodeCopy.AttemptsLeftText(new EchoLocalizer(), left));

    [Theory]
    [InlineData("2", 2)]
    [InlineData("0", 0)]
    [InlineData("3", 3)]
    [InlineData("4", null)]
    [InlineData("-1", null)]
    [InlineData("two", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void ParseAttemptsLeft_TakesOnlyWhatTheServerCouldHaveSaid(string? value, int? expected) =>
        Assert.Equal(expected, PhoneCodeCopy.ParseAttemptsLeft(value));

    [Theory]
    [InlineData(42, "0:42")]
    [InlineData(60, "1:00")]
    [InlineData(5, "0:05")]
    public void Countdown_IsMinutesAndTwoDigitSeconds(int seconds, string text) =>
        Assert.Equal(text, PhoneCodeCopy.Countdown(seconds));

    [Fact]
    public void AvailableAfter_IsTheServersIntervalAfterASend_AndTheSecondsItReportedAfterARefusal()
    {
        var clock = new FixedTime(new DateTimeOffset(2026, 11, 16, 12, 0, 0, TimeSpan.Zero));

        Assert.Equal(clock.GetUtcNow().AddSeconds(60), PhoneCodeCopy.AvailableAfter(clock));
        Assert.Equal(clock.GetUtcNow().AddSeconds(17), PhoneCodeCopy.AvailableAfter(clock, 17));
        Assert.Equal(clock.GetUtcNow().AddSeconds(60), PhoneCodeCopy.AvailableAfter(clock, 0));
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
