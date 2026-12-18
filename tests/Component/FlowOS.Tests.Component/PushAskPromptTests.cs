// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Notifications;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// D24-P1 (#7460): the push ask comes after an action, only while the device can still be asked, and a «Не зараз» is not repeated within 30 days.
public sealed class PushAskPromptTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 19, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("default", true)]
    [InlineData("ios-tab", true)]
    [InlineData("granted", false)]
    [InlineData("denied", false)]
    [InlineData("unsupported", false)]
    [InlineData(null, false)]
    public void ShouldAsk_OnlyWhileTheDeviceCanStillBeAsked(string? state, bool expected) =>
        Assert.Equal(expected, PushAskPrompt.ShouldAsk(state, null, Now));

    [Theory]
    [InlineData(0, false)]
    [InlineData(29, false)]
    [InlineData(30, true)]
    [InlineData(90, true)]
    public void ShouldAsk_RespectsARefusalFor30Days(int daysAgo, bool expected) =>
        Assert.Equal(expected, PushAskPrompt.ShouldAsk("default", Now.AddDays(-daysAgo), Now));
}

// Board PushAsk (D24-P1, #7460): the sheet, its keys and the refusal's storage.
public sealed class PushAskSheetTests : FlowOSTestContext
{
    private static readonly PushAskOffer Offer = new("Марія", "Запит на заміну · ср, 14 жовт., 19:00");
    private int _answered;
    private int _declined;

    private IRenderedComponent<PushAskSheet> RenderSheet(string state)
    {
        JSInterop.Setup<string>("flowosPushState").SetResult(state);
        JSInterop.Setup<string>("flowosRequestPushPermission").SetResult("granted");
        return Render<PushAskSheet>(p => p
            .Add(x => x.Offer, Offer)
            .Add(x => x.OnDecline, EventCallback.Factory.Create(this, () => _declined++))
            .Add(x => x.OnAnswered, EventCallback.Factory.Create(this, () => _answered++)));
    }

    [Fact]
    public void OnAnUndecidedDevice_TheSheetNamesWhoAnswers_AndTheMainKeyAsksForThePermission()
    {
        var cut = RenderSheet("default");

        Assert.Contains("Марія", cut.Find(".psc-title").TextContent);
        Assert.Contains("Запит на заміну", cut.Markup);
        Assert.Empty(cut.FindAll(".pa-how"));

        cut.Find(".psc-foot button.ar-key").Click();

        cut.WaitForAssertion(() => Assert.Equal(1, _answered));
        JSInterop.VerifyInvoke("flowosRequestPushPermission");
    }

    [Fact]
    public void ABrowserPromptClosedWithoutAChoice_IsANotNow_AndNotAnAnswer()
    {
        var cut = RenderSheet("default");
        JSInterop.Setup<string>("flowosRequestPushPermission").SetResult("default");

        cut.Find(".psc-foot button.ar-key").Click();

        cut.WaitForAssertion(() => Assert.Equal(1, _declined));
        Assert.Equal(0, _answered);
    }

    [Fact]
    public void OnAnIphoneTab_TheHintWithHowIsShown_AndNothingIsAskedUntilTheAppIsOnTheHomeScreen()
    {
        var cut = RenderSheet("ios-tab");

        Assert.Single(cut.FindAll(".pa-how"));
        cut.Find("button.pa-main").Click();

        Assert.Equal(0, _answered);
        JSInterop.VerifyNotInvoke("flowosRequestPushPermission");
    }
}

public sealed class PushAskPromptStorageTests : FlowOSTestContext
{
    [Fact]
    public async Task ANotNow_IsStoredWithItsDate_AndIsNotAskedAgainWithin30Days()
    {
        JSInterop.Setup<string>("flowosPushState").SetResult("default");
        var declinedAt = JSInterop.Setup<double?>("flowosPushAskDeclinedAt", _ => true);
        declinedAt.SetResult(null);
        var now = new DateTimeOffset(2026, 11, 19, 12, 0, 0, TimeSpan.Zero);
        var prompt = new PushAskPrompt(new FlowOS.Web.Notifications.JsPushAskDeviceState(JSInterop.JSRuntime), new FixedClock(now));

        await prompt.OfferAsync("Марія", "ctx");
        Assert.NotNull(prompt.Current);

        await prompt.DeclineAsync();
        Assert.Null(prompt.Current);
        Assert.Contains(JSInterop.Invocations, i => i.Identifier == "flowosPushAskDeclinedAt" && i.Arguments is [true]);

        var recent = new PushAskPrompt(new FlowOS.Web.Notifications.JsPushAskDeviceState(JSInterop.JSRuntime), new FixedClock(now));
        declinedAt.SetResult(now.AddDays(-3).ToUnixTimeMilliseconds());
        await recent.OfferAsync("Марія", "ctx");
        Assert.Null(recent.Current);
    }
}

file sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}
