using System.Globalization;
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;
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
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X108 (#13701, boards ActualNext, DeskActualNext): «Наступне заняття» in «Актуальне», through the page itself.
public sealed class FeedPageNextClassTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = TimeProvider.System.GetUtcNow();
    private static readonly PlatformActorId Person = new(Guid.NewGuid());
    private readonly INextClassReader _reader = Substitute.For<INextClassReader>();
    private readonly IWaiterHintClient _hints = Substitute.For<IWaiterHintClient>();
    private readonly IHiddenBannerClient _hidden = Substitute.For<IHiddenBannerClient>();
    private readonly NextClass _next = new(Guid.NewGuid(), "Evening vinyasa", Now.AddDays(3), "Yoga", "Maria Bondar", Guid.NewGuid(), Now.AddDays(-1));

    public FeedPageNextClassTests()
    {
        JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}").SetupVoid("centreNow", _ => true).SetVoidResult();
        UseWallClock();
        ViewAs(AppFacet.Student);
        _hidden.GetAsync(default, default).ReturnsForAnyArgs([]);
        _reader.GetAsync(default, default).ReturnsForAnyArgs(_next);
        Services.AddSingleton(_hidden);
        Services.AddSingleton(_reader);
        Services.AddSingleton(_hints);
        Services.AddSingleton(Substitute.For<IEventDetailClient>());
        Services.AddSingleton(Substitute.For<IFollowClient>());
        Services.AddSingleton(Substitute.For<FlowOS.Web.Attendance.IAttendanceAdminClient>());
        Services.AddSingleton(Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddSingleton(Substitute.For<FlowOS.Web.Attendance.IWalkInPaymentClient>());
    }

    [Fact]
    public void TheNextClass_StandsAsARow_WithTheLeadersShortName()
    {
        var cut = RenderFeed([Upcoming()]);

        var row = cut.WaitForElement("[data-testid=next-class]");
        Assert.Contains("Next class", row.TextContent);
        Assert.Contains("Evening vinyasa", row.TextContent);
        Assert.Contains("Maria B.", row.TextContent);
        Assert.DoesNotContain("Bondar", row.TextContent);
    }

    [Fact]
    public void Book_OpensTheSheetOfThatClass()
    {
        var cut = RenderFeed([Upcoming()]);

        cut.WaitForElement("[data-testid=next-class] .next-book").Click();

        cut.WaitForAssertion(() => Assert.Equal(_next.SlotId, Assert.Single(cut.FindComponents<EventDetail>()).Instance.SlotId));
    }

    [Fact]
    public void Hide_TakesTheRowAway_AndIsRememberedForTheAttendedClass()
    {
        var cut = RenderFeed([Upcoming()]);

        cut.WaitForElement("[data-testid=next-class] .next-hide").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=next-class]")));
        cut.WaitForAssertion(() => _hidden.Received(1).HideAsync(Person, HiddenBannerKind.NextClass, _next.AfterSlotId, null, Arg.Any<CancellationToken>()));
    }

    [Theory]
    [InlineData(HiddenBannerKind.NextClass)]
    [InlineData(HiddenBannerKind.WaiterHint)]
    public void ClosedBeforeForThatClass_EitherWay_ThereIsNoRow(HiddenBannerKind kind)
    {
        _hidden.GetAsync(default, default).ReturnsForAnyArgs([new HiddenBannerDto(kind, _next.AfterSlotId, null)]);

        var cut = RenderFeed([Upcoming()]);

        cut.WaitForElement(".fd-item");
        Assert.Empty(cut.FindAll("[data-testid=next-class]"));
    }

    [Fact]
    public void WhileTheHintAsks_ThereIsNoRow_AndClosingItDoesNotBringTheRow()
    {
        var hint = new WaiterHint(
            new FeedEventItemDto(_next.AfterSlotId, "Guitar basics", Now.AddMinutes(-70), Now.AddMinutes(-10), "Studio", "Leader", BookingId: Guid.NewGuid(), PastMark: ViewerAttendanceMark.Attended),
            Guid.NewGuid(), Now.AddDays(2), FlowWaiterTone.Playful);
        _hints.GetAsync(default, default).ReturnsForAnyArgs(hint);

        var cut = RenderFeed([Upcoming()]);

        var close = cut.WaitForElement("[data-testid=waiter-close]");
        Assert.Empty(cut.FindAll("[data-testid=next-class]"));
        close.Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=waiter-hint]")));
        Assert.Empty(cut.FindAll("[data-testid=next-class]"));
    }

    [Fact]
    public void WithAnEmptyFeed_TheRowStandsAlone_WithoutTheEmptyPhrase()
    {
        var cut = RenderFeed([]);

        cut.WaitForElement("[data-testid=next-class]");
        Assert.Empty(cut.FindAll(".fd-empty"));
        Assert.Empty(cut.FindAll("[data-testid=needs-action]"));
    }

    [Fact]
    public void WithNothingToOffer_TheEmptyStateStaysAsItWas()
    {
        _reader.GetAsync(default, default).ReturnsForAnyArgs((NextClass?)null);

        var cut = RenderFeed([Upcoming()]);

        cut.WaitForElement("[data-testid=needs-action]");
        Assert.Empty(cut.FindAll("[data-testid=next-class]"));
    }

    [Fact]
    public void WithTheFlagOff_NothingIsRead()
    {
        var cut = RenderFeed([Upcoming()], flagOn: false);

        cut.WaitForElement(".fd-item");
        Assert.Empty(cut.FindAll("[data-testid=next-class]"));
        _reader.DidNotReceiveWithAnyArgs().GetAsync(default, default);
    }

    private static FeedEventItemDto Upcoming() =>
        new(Guid.NewGuid(), "English", Now.AddDays(1), Now.AddDays(1).AddHours(1), "Studio", "Leader", BookingId: Guid.NewGuid());

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(IReadOnlyList<IEventFeedItem> items, bool flagOn = true)
    {
        Services.AddSingleton<IReleaseFlagGate>(flagOn ? new OnlyReleaseFlagGate(ReleaseFlags.FeedWaiterHint, ReleaseFlags.FeedNextClass) : new OffReleaseFlagGate());

        var store = Substitute.For<IActiveFeedStore>();
        store.GetGroupsAsync(default, default, default!).ReturnsForAnyArgs(
            [new FeedGroup(FeedGroupPolicy.ActualId, "Feed.GroupStudio", false, FeedRole.Student, (_, _) => { return Task.FromResult(items); })]);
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
