// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Billing;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #6311 — the teacher's own cancellation-window row on /practitioner/settings → «Бронювання».
public sealed class BookingSettingsBodyTests : FlowOSTestContext
{
    private static readonly PlatformActorId Actor = PlatformActorId.New();

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderBody(SpyPolicyClient policy)
    {
        Services.AddSingleton<IPractitionerBookingPolicyClient>(policy);
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Actor.Value.ToString())], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<BookingSettingsBody>());
    }

    [Fact]
    public void ShowsTheStoredWindow()
    {
        var cut = RenderBody(new SpyPolicyClient { Hours = 9 });

        cut.WaitForAssertion(() =>
            Assert.Equal("9", cut.Find("input[name='cancellation-window-hours']").GetAttribute("value")));
    }

    [Fact]
    public void ChangingTheWindow_CommitsInline_ForTheSignedInActor()
    {
        var policy = new SpyPolicyClient();
        var cut = RenderBody(policy);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='cancellation-window-hours']")));

        cut.Find("input[name='cancellation-window-hours']").Change("12");

        cut.WaitForAssertion(() =>
        {
            Assert.Equal((Actor, 12), policy.LastSet);
            Assert.Contains("flow-inline-message-success", cut.Markup);
        });
    }

    [Fact]
    public void NotANumber_ShowsInlineError_NeverCallsTheClient()
    {
        var policy = new SpyPolicyClient();
        var cut = RenderBody(policy);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[name='cancellation-window-hours']")));

        cut.Find("input[name='cancellation-window-hours']").Change("soon");

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.Null(policy.LastSet);
    }

    [Fact]
    public void RefusedNegativeWindow_ShowsTheLocalizedError_AndRevertsTheBox()
    {
        var policy = new SpyPolicyClient { Hours = 6, Reject = true };
        var cut = RenderBody(policy);
        cut.WaitForAssertion(() =>
            Assert.Equal("6", cut.Find("input[name='cancellation-window-hours']").GetAttribute("value")));

        cut.Find("input[name='cancellation-window-hours']").Change("-3");

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("flow-inline-message-error", cut.Markup);
            Assert.Equal("6", cut.Find("input[name='cancellation-window-hours']").GetAttribute("value"));
        });
    }

    // #6957 / DEC-165 / #6978 / #7157 — the format and room link /practitioner/events/new opens with. The format is
    // two switches over one stored value; Pro is asked by the handler at the write, so a refusal must revert the
    // switches, say why and offer the way out.
    private const string LinkField = "input[name='default-meeting-link']";
    private const string OfflineSwitch = "button[name='default-offline']";
    private const string OnlineSwitch = "button[name='default-online']";

    private readonly IClassDefaultsClient _defaults = Substitute.For<IClassDefaultsClient>();

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderWithDefaults(ClassDefaults stored)
    {
        _defaults.GetForTeacherAsync(Actor, Arg.Any<CancellationToken>()).Returns(stored);
        Services.AddSingleton(_defaults);
        var cut = RenderBody(new SpyPolicyClient());
        OpenOnlineGroup(cut);
        cut.WaitForAssertion(() => Assert.False(cut.Find(LinkField).HasAttribute("disabled")));
        return cut;
    }

    // #7157 — online is the page's one accordion and opens collapsed; open it to reach the link and its switch.
    private static void OpenOnlineGroup(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fac-head")));
        cut.Find(".fac-head").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(LinkField)));
    }

    private void RegisterProState(bool grantsPro)
    {
        var billing = Substitute.For<ISubscriptionBillingClient>();
        billing.GetForPractitionerAsync(Actor, Arg.Any<CancellationToken>()).Returns(new SubscriptionBillingView(
            grantsPro ? SubscriptionViewState.Active : SubscriptionViewState.Free,
            null, null, null, null, null, CancelRequested: false, GrantsPro: grantsPro));
        Services.AddSingleton(billing);
    }

    private static bool IsOn(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string switchSelector) =>
        cut.Find(switchSelector).GetAttribute("aria-checked") == "true";

    [Fact]
    public void WithoutPro_TheOnlineControlsAreVisibleButInert_MarkedPro_WithAnUpgradeLink()
    {
        RegisterProState(grantsPro: false);
        _defaults.GetForTeacherAsync(Actor, Arg.Any<CancellationToken>()).Returns(ClassDefaults.None);
        Services.AddSingleton(_defaults);
        var cut = RenderBody(new SpyPolicyClient());
        OpenOnlineGroup(cut);

        Assert.Equal("Pro", cut.Find(".bks-pro-badge").TextContent.Trim());
        Assert.Equal("/practitioner/settings/billing/plans", cut.Find(".fac-aside a").GetAttribute("href"));
        Assert.Equal("Upgrade", cut.Find(".fac-aside a").TextContent.Trim());
        // the aside sits beside the header button, never inside it
        Assert.Empty(cut.FindAll(".fac-head a"));
        Assert.True(cut.Find(LinkField).HasAttribute("disabled"));
        Assert.True(cut.Find(OnlineSwitch).HasAttribute("disabled"));
    }

    [Fact]
    public void WithoutPro_NothingIsWritten()
    {
        RegisterProState(grantsPro: false);
        _defaults.GetForTeacherAsync(Actor, Arg.Any<CancellationToken>()).Returns(ClassDefaults.None);
        Services.AddSingleton(_defaults);
        var cut = RenderBody(new SpyPolicyClient());
        OpenOnlineGroup(cut);

        cut.Find(LinkField).Change("https://meet.example.com/my-room");
        cut.Find(OnlineSwitch).Click();

        _defaults.DidNotReceiveWithAnyArgs().SetForTeacherAsync(default, default!, default);
    }

    [Fact]
    public void WithPro_NoBadge_AndTheControlsWork()
    {
        RegisterProState(grantsPro: true);
        var cut = RenderWithDefaults(ClassDefaults.None);

        Assert.Empty(cut.FindAll(".bks-pro-badge"));
        Assert.False(cut.Find(LinkField).HasAttribute("disabled"));
        Assert.False(cut.Find(OnlineSwitch).HasAttribute("disabled"));
    }

    [Fact]
    public void TheOfflinePart_IsNotAnAccordion_AndOnlineIsTheOnlyOne_Collapsed()
    {
        var cut = RenderBody(new SpyPolicyClient());
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fac-head")));

        Assert.Equal("false", cut.Find(".fac-head").GetAttribute("aria-expanded"));
        Assert.Equal("Online", cut.Find(".fac-label").TextContent.Trim());
        // the window and the offline switch sit outside any accordion body
        Assert.Empty(cut.FindAll(".fac input[name='cancellation-window-hours']"));
        Assert.Empty(cut.FindAll($".fac {OfflineSwitch}"));
        Assert.NotEmpty(cut.FindAll(OfflineSwitch));
    }

    [Fact]
    public void ThereIsNoFormatPicker_AnymoreThanTheOldGroupCaption()
    {
        var cut = RenderWithDefaults(ClassDefaults.None);

        Assert.Empty(cut.FindAll("[name='default-class-format']"));
        Assert.Empty(cut.FindAll(".opt-chip"));
        Assert.DoesNotContain("For students", cut.Markup);
    }

    [Fact]
    public void ShowsTheStoredDefaultFormatAndLink()
    {
        var cut = RenderWithDefaults(new ClassDefaults(ClassFormat.Online, "https://meet.example.com/my-room"));

        Assert.Equal("https://meet.example.com/my-room", cut.Find(LinkField).GetAttribute("value"));
        Assert.True(IsOn(cut, OnlineSwitch));
        Assert.False(IsOn(cut, OfflineSwitch));
    }

    [Fact]
    public void NothingStored_ReadsAsOffline_WithAnEmptyLink()
    {
        var cut = RenderWithDefaults(ClassDefaults.None);

        Assert.Equal(string.Empty, cut.Find(LinkField).GetAttribute("value") ?? string.Empty);
        Assert.True(IsOn(cut, OfflineSwitch));
        Assert.False(IsOn(cut, OnlineSwitch));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExactlyOneSwitchIsOn_AndTheOnOneCannotBeSwitchedOff(bool online)
    {
        var cut = RenderWithDefaults(online ? new ClassDefaults(ClassFormat.Online, null) : ClassDefaults.None);

        Assert.NotEqual(IsOn(cut, OfflineSwitch), IsOn(cut, OnlineSwitch));
        var on = cut.Find(online ? OnlineSwitch : OfflineSwitch);
        var off = cut.Find(online ? OfflineSwitch : OnlineSwitch);
        Assert.True(on.HasAttribute("disabled"));
        Assert.False(off.HasAttribute("disabled"));

        on.Click();

        _defaults.DidNotReceiveWithAnyArgs().SetForTeacherAsync(default, default!, default);
    }

    [Fact]
    public void SwitchingOnlineOn_CommitsTheFormatForTheSignedInActor_KeepingTheStoredLink_AndTurnsOfflineOff()
    {
        var cut = RenderWithDefaults(new ClassDefaults(null, "https://meet.example.com/my-room"));

        cut.Find(OnlineSwitch).Click();

        cut.WaitForAssertion(() =>
        {
            _defaults.Received(1).SetForTeacherAsync(
                Actor, new ClassDefaults(ClassFormat.Online, "https://meet.example.com/my-room"), Arg.Any<CancellationToken>());
            Assert.True(IsOn(cut, OnlineSwitch));
            Assert.False(IsOn(cut, OfflineSwitch));
        });
    }

    [Fact]
    public void SwitchingOfflineOn_ClearsTheStoredFormat_KeepingTheLink_AndTurnsOnlineOff()
    {
        var cut = RenderWithDefaults(new ClassDefaults(ClassFormat.Online, "https://meet.example.com/my-room"));

        cut.Find(OfflineSwitch).Click();

        cut.WaitForAssertion(() =>
        {
            _defaults.Received(1).SetForTeacherAsync(
                Actor, new ClassDefaults(null, "https://meet.example.com/my-room"), Arg.Any<CancellationToken>());
            Assert.True(IsOn(cut, OfflineSwitch));
            Assert.False(IsOn(cut, OnlineSwitch));
        });
    }

    [Fact]
    public void TypingALink_CommitsItInline()
    {
        var cut = RenderWithDefaults(ClassDefaults.None);

        cut.Find(LinkField).Change("https://meet.example.com/my-room");

        cut.WaitForAssertion(() =>
        {
            _defaults.Received(1).SetForTeacherAsync(
                Actor, new ClassDefaults(null, "https://meet.example.com/my-room"), Arg.Any<CancellationToken>());
            Assert.Contains("flow-inline-message-success", cut.Markup);
        });
    }

    [Fact]
    public void ABadLink_ShowsTheSlotsOwnRefusal_AndRevertsTheBox()
    {
        _defaults.SetForTeacherAsync(Actor, Arg.Any<ClassDefaults>(), Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException(DomainErrorCodes.Schedule.MeetingLinkInvalid));
        var cut = RenderWithDefaults(new ClassDefaults(null, "https://meet.example.com/my-room"));

        cut.Find(LinkField).Change("http://insecure.example.com/room");

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("flow-inline-message-error", cut.Markup);
            Assert.Equal("https://meet.example.com/my-room", cut.Find(LinkField).GetAttribute("value"));
        });
    }

    [Fact]
    public void WithoutPro_TheRefusalCarriesAnUpgradePath_AndTheSwitchesRevert()
    {
        _defaults.SetForTeacherAsync(Actor, Arg.Any<ClassDefaults>(), Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException(DomainErrorCodes.Platform.ProRequired));
        var cut = RenderWithDefaults(ClassDefaults.None);

        cut.Find(OnlineSwitch).Click();

        cut.WaitForAssertion(() =>
        {
            var message = cut.Find("p.flow-inline-message-error");
            Assert.Contains("Pro", message.TextContent);
            Assert.Equal("/practitioner/settings/billing/plans", message.QuerySelector("a")!.GetAttribute("href"));
            Assert.True(IsOn(cut, OfflineSwitch));
            Assert.False(IsOn(cut, OnlineSwitch));
            Assert.False(cut.Find(LinkField).HasAttribute("disabled"));
        });
    }

    private sealed class SpyPolicyClient : IPractitionerBookingPolicyClient
    {
        public int Hours { get; init; } = 4;
        public bool Reject { get; init; }
        public (PlatformActorId Actor, int Hours)? LastSet { get; private set; }

        public Task<int> GetCancellationWindowHoursAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(Hours);

        public Task SetCancellationWindowHoursAsync(PlatformActorId actorId, int hours, CancellationToken cancellationToken)
        {
            if (Reject)
                throw new InvalidOperationException(FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Practitioner.InvalidCancellationWindow);
            LastSet = (actorId, hours);
            return Task.CompletedTask;
        }
    }
}
