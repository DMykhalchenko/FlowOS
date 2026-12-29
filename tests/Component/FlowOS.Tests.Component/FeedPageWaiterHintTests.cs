using System.Globalization;
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Notifications;
using FlowOS.Web.Notifications.ActionItems;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Security;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-452, D52-K24 (#13678, boards WaiterAsk, WaiterPressed, WaiterReady, WaiterCalm): the hint in «Актуальне», through the page itself.
public sealed class FeedPageWaiterHintTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = TimeProvider.System.GetUtcNow();
    private readonly IWaiterHintClient _hints = Substitute.For<IWaiterHintClient>();
    private readonly IHiddenBannerClient _hidden = Substitute.For<IHiddenBannerClient>();
    private readonly WaiterHint _hint = new(
        new FeedEventItemDto(Guid.NewGuid(), "Guitar basics", Now.AddMinutes(-70), Now.AddMinutes(-10), "Studio", "Leader", BookingId: Guid.NewGuid(), PastMark: ViewerAttendanceMark.Attended),
        Guid.NewGuid(), Now.AddDays(2), FlowWaiterTone.Playful);
    private int _loads;

    public FeedPageWaiterHintTests()
    {
        JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}").SetupVoid("centreNow", _ => true).SetVoidResult();
        UseWallClock();
        ViewAs(AppFacet.Student);
        _hidden.GetAsync(default, default).ReturnsForAnyArgs([]);
        _hints.GetAsync(default, default).ReturnsForAnyArgs(_hint);
        _hints.IsStillOpenAsync(_hint, Arg.Any<CancellationToken>()).Returns(true);
        Services.AddSingleton(_hidden);
        Services.AddSingleton(_hints);
        Services.AddSingleton(Substitute.For<IEventDetailClient>());
        Services.AddSingleton(Substitute.For<IFollowClient>());
        Services.AddSingleton(Substitute.For<FlowOS.Web.Attendance.IAttendanceAdminClient>());
        Services.AddSingleton(Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddSingleton(Substitute.For<FlowOS.Web.Attendance.IWalkInPaymentClient>());
    }

    [Fact]
    public void TheClassThatHasJustEnded_StaysOnTheScreen_WithTheHintRightUnderIt()
    {
        var cut = RenderFeed([Upcoming()]);

        var hint = cut.WaitForElement("[data-testid=waiter-hint]");
        Assert.Contains("Guitar basics", hint.TextContent);
        Assert.Equal(2, cut.FindAll(".fd-item").Count);
        var above = hint.ParentElement!.PreviousElementSibling!;
        Assert.Contains("Guitar basics", above.TextContent);
        Assert.Contains("fd-item", above.ClassName);
    }

    [Fact]
    public void WithNothingElseInTheFeed_TheHintStillStands()
    {
        var cut = RenderFeed([]);

        cut.WaitForElement("[data-testid=waiter-hint]");
        Assert.Single(cut.FindAll(".fd-item"));
    }

    [Fact]
    public void WithTheFlagOff_NothingIsAskedAndNothingIsRead()
    {
        var cut = RenderFeed([Upcoming()], flagOn: false);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd-item")));
        Assert.Empty(cut.FindAll("[data-testid=waiter-hint]"));
        _hints.DidNotReceiveWithAnyArgs().GetAsync(default, default);
    }

    [Fact]
    public void AHostView_IsNotAsked()
    {
        ViewAs(AppFacet.Host);

        var cut = RenderFeed([Upcoming()]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd-item")));
        _hints.DidNotReceiveWithAnyArgs().GetAsync(default, default);
    }

    [Fact]
    public void AHintThatCouldNotBeRead_LeavesTheFeedAlone()
    {
        _hints.GetAsync(default, default).ThrowsAsyncForAnyArgs(new TimeoutException());

        var cut = RenderFeed([Upcoming()]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd-item")));
        Assert.Empty(cut.FindAll("[data-testid=waiter-hint]"));
    }

    [Fact]
    public void ATrustRequestInTheFeed_ComesFirst()
    {
        var cut = RenderFeed([new TrustReflectionFeedItem(Guid.NewGuid(), Guid.NewGuid(), "Yoga", "Studio", Now.AddMinutes(-5)), Upcoming()]);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd-item")));
        Assert.Empty(cut.FindAll("[data-testid=waiter-hint]"));
    }

    [Fact]
    public void AnAlarmOfTheirNextClass_TakesTheHintAway()
    {
        var cut = RenderFeed([Upcoming() with { InAlarm = true, AlarmSince = Now.AddMinutes(-2) }]);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd-item")));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=waiter-hint]")));
    }

    [Fact]
    public void TheFirstPressOpensNothing_TheSecondOpensTheSheetOfTheOfferedDate()
    {
        var cut = RenderFeed([Upcoming()]);
        cut.WaitForElement("[data-testid=waiter-key]").Click();
        cut.WaitForAssertion(() => Assert.Equal("actionready", cut.Find("[data-testid=waiter-hint]").GetAttribute("data-phase")));

        Assert.Empty(cut.FindComponents<EventDetail>());
        _hints.DidNotReceiveWithAnyArgs().IsStillOpenAsync(default!, default);
        var when = StudioClock.ToDisplay(_hint.OfferStartUtc).ToString("ddd HH:mm", CultureInfo.CurrentCulture);
        Assert.Contains(when, cut.Find(".fwm-action").TextContent);

        PressUntil(cut, () => Assert.Equal(_hint.OfferSlotId, cut.FindComponent<EventDetail>().Instance.SlotId));
        Services.GetRequiredService<IEventDetailClient>().DidNotReceiveWithAnyArgs().RegisterAsync(default, default, default, default);
    }

    [Fact]
    public void ADateTakenMeanwhile_IsNotOpened_AndTheFeedIsReadAgain()
    {
        _hints.IsStillOpenAsync(_hint, Arg.Any<CancellationToken>()).Returns(false);
        var cut = RenderFeed([Upcoming()]);
        cut.WaitForElement("[data-testid=waiter-key]").Click();
        cut.WaitForAssertion(() => Assert.Equal("actionready", cut.Find("[data-testid=waiter-hint]").GetAttribute("data-phase")));
        var loads = _loads;
        _hints.GetAsync(default, default).ReturnsForAnyArgs((WaiterHint?)null);

        PressUntil(cut, () => Assert.Empty(cut.FindAll("[data-testid=waiter-hint]")));

        Assert.True(_loads > loads);
        Assert.Empty(cut.FindComponents<EventDetail>());
    }

    // The feed is read again under an open hint, and the ended row comes back with another field changed.
    [Fact]
    public void ARereadOfTheFeed_DoesNotTakeAPressedHintBackToItsQuestion()
    {
        _hints.IsStillOpenAsync(_hint, Arg.Any<CancellationToken>()).Returns(false);
        var cut = RenderFeed([Upcoming()]);
        cut.WaitForElement("[data-testid=waiter-key]").Click();
        cut.WaitForAssertion(() => Assert.Equal("actionready", cut.Find("[data-testid=waiter-hint]").GetAttribute("data-phase")));
        _hints.GetAsync(default, default).ReturnsForAnyArgs(_hint with { Ended = _hint.Ended with { Title = "Guitar, renamed" } });

        PressUntil(cut, () => Assert.Contains("Guitar, renamed", cut.Find(".fd-item").TextContent));

        Assert.Equal("actionready", cut.Find("[data-testid=waiter-hint]").GetAttribute("data-phase"));
    }

    [Fact]
    public void TheCross_IsRememberedForThePerson_AndTheHintLeaves()
    {
        var cut = RenderFeed([Upcoming()]);

        cut.WaitForElement("[data-testid=waiter-close]").Click();

        cut.WaitForAssertion(() => _hidden.Received(1).HideAsync(Person, HiddenBannerKind.WaiterHint, _hint.Ended.SlotId, null, Arg.Any<CancellationToken>()));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=waiter-hint]")));
    }

    private static readonly PlatformActorId Person = new(Guid.NewGuid());

    private static FeedEventItemDto Upcoming() =>
        new(Guid.NewGuid(), "English", Now.AddDays(1), Now.AddDays(1).AddHours(1), "Studio", "Leader", BookingId: Guid.NewGuid());

    // The component ignores a press until its motion has ended, so the second press repeats until it lands.
    private static void PressUntil(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, Action landed) =>
        cut.WaitForAssertion(() =>
        {
            if (cut.FindAll("[data-testid=waiter-key]") is [var key, ..])
                key.Click();
            landed();
        });

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(IReadOnlyList<IEventFeedItem> items, bool flagOn = true)
    {
        Services.AddSingleton<IReleaseFlagGate>(flagOn ? new OnlyReleaseFlagGate(ReleaseFlags.FeedWaiterHint) : new OffReleaseFlagGate());

        var store = Substitute.For<IActiveFeedStore>();
        store.GetGroupsAsync(default, default, default!).ReturnsForAnyArgs(
            [new FeedGroup(FeedGroupPolicy.ActualId, "Feed.GroupStudio", false, FeedRole.Student, (_, _) => { _loads++; return Task.FromResult(items); })]);
        store.GetLoader(default).ReturnsForAnyArgs((_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]));
        store.GetAggregateLoader(default, default, default!).ReturnsForAnyArgs((_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]));
        Services.AddSingleton(store);
        Services.AddSingleton(Substitute.For<IFeedAssistProvider>());

        var students = Substitute.For<IStudentClient>();
        Services.AddSingleton(students);
        var actions = Substitute.For<IActionItemsClient>();
        actions.GetOpenAsync(default, default).ReturnsForAnyArgs([]);
        actions.GetClosedAsync(default, default, default).ReturnsForAnyArgs([]);
        Services.AddSingleton(actions);

        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowClaimTypes.PlatformActorId, Person.Value.ToString())], "test"));
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?group={FeedGroupPolicy.ActualId}");
        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());
    }
}
