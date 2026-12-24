using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web;
using FlowOS.Web.Components;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Web.Feed;
using FlowOS.Web.Notifications.ActionItems;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Security;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using Xunit;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// #7311 (D14-H1, H4) — «Потребує дії · N» tops «Актуальне» and only there.
public sealed class FeedPageNeedsActionTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();

    public FeedPageNeedsActionTests()
    {
        var feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
    }

    [Fact]
    public void Actual_ShowsTheOpenActions_WithTheirCount()
    {
        var cut = RenderFeed(FeedGroupPolicy.ActualId, new StubActionItems([OpenRow("Ранкова хатха")]));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".na-row")));
        Assert.Equal("1", cut.Find(".na-title .na-count").TextContent.Trim());
        Assert.Equal("Ранкова хатха", cut.Find(".na-name").TextContent);
    }

    [Fact]
    public void Actual_WithNothingOpen_ShowsTheOneEmptyRow()
    {
        var cut = RenderFeed(FeedGroupPolicy.ActualId, new StubActionItems([]));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".na-empty")));
        Assert.Empty(cut.FindAll(".na-row"));
    }

    [Fact]
    public void AnotherCell_DoesNotShowTheBlock()
    {
        var cut = RenderFeed(FeedGroupPolicy.StudioId, new StubActionItems([OpenRow("Ранкова хатха")]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ff-pill[data-category='view'], .fd-empty-msg, .fd-item")));
        Assert.Empty(cut.FindAll("[data-testid=needs-action]"));
    }

    // D52-X66c (#12216, board ActualProLimit80): the feed asks the limit client once and draws what it returns as a row of the block, counted in the title.
    [Fact]
    public void TheOnlinePaymentLimitRow_IsDrawnInTheBlock_FromTheClient()
    {
        var client = NSubstitute.Substitute.For<FlowOS.Web.Payments.IOnlinePaymentLimitReminderClient>();
        client.GetAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<FlowOS.Web.Payments.OnlinePaymentLimitReminder>>(
            [new FlowOS.Web.Payments.OnlinePaymentLimitReminder(FlowOS.Web.Payments.PaymentsSubject.Studio(TenantGuid), 16, 20, false, "/settings/plans")]));
        Services.AddSingleton(client);

        var cut = RenderFeed(FeedGroupPolicy.ActualId, new StubActionItems([]));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=online-limit-row]")));
        Assert.Equal("1", cut.Find(".na-title .na-count").TextContent.Trim());
        Assert.Empty(cut.FindAll(".na-empty"));
    }

    // #12093 (board ActualProNoCard): the feed asks for the card-missing row and draws what it gets.
    [Fact]
    public void TheCardMissingRow_IsDrawnInTheBlock_FromTheClient()
    {
        var client = NSubstitute.Substitute.For<FlowOS.Web.Billing.IProCardMissingRowClient>();
        client.GetAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<FlowOS.Web.Billing.ProCardMissingRow?>(
            new FlowOS.Web.Billing.ProCardMissingRow(new DateTimeOffset(2099, 1, 14, 8, 0, 0, TimeSpan.Zero), "/admin/settings?active=subscription")));
        Services.AddSingleton(client);

        var cut = RenderFeed(FeedGroupPolicy.ActualId, new StubActionItems([]));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=pro-card-missing-row]")));
        Assert.Equal("1", cut.Find(".na-title .na-count").TextContent.Trim());
    }

    // D20-T1 (#12046, board ActualReflect): behind Release.Feed.ReflectionRow the door to «Як пройшло?» is a row of «Потребує дії», and the card leaves the stream.
    private static TrustReflectionFeedItem Reflection() =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Вечірня віньяса", "Студія", StudioClock.FromWallClock(StudioClock.Today.AddHours(8)));

    [Fact]
    public void FlagOn_TheReflectionIsARowOfTheBlock_NotACardInTheStream()
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.FeedReflectionRow));

        var cut = RenderFeed(FeedGroupPolicy.ActualId, new StubActionItems([]), items: [Reflection()]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=reflection-todo-row]")));
        Assert.Equal("1", cut.Find(".na-title .na-count").TextContent.Trim());
        Assert.Empty(cut.FindAll(".fc-trust-label"));
    }

    [Fact]
    public void FlagOff_TheReflectionStaysACardInTheStream()
    {
        var cut = RenderFeed(FeedGroupPolicy.ActualId, new StubActionItems([]), items: [Reflection()]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fc-trust-label")));
        Assert.Empty(cut.FindAll("[data-testid=reflection-todo-row]"));
        Assert.Single(cut.FindAll(".na-empty"));
    }

    // «Роль» (#9446, D13-N5 as amended 03.11, named «Роль» 24.12): «Актуальне» draws it, all three on at rest, over the rows the cell already carries from the legs they came from.
    private static StudentFeedItemDto Row(string title, CalendarEventSource source, int days)
    {
        var start = TimeProvider.System.GetUtcNow().AddDays(days);
        return new(Guid.NewGuid(), title, start, start.AddHours(1), "Студія", "Марія Б.", CalendarSource: source);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderSourced() => RenderFeed(
        FeedGroupPolicy.ActualId,
        new StubActionItems([]),
        items: [Row("Моє заняття", CalendarEventSource.Own, 2), Row("Заняття викладача", CalendarEventSource.FollowedTeacher, 3), Row("Заняття простору", CalendarEventSource.FollowedStudio, 4)]);

    private static void OpenSource(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        cut.FindAll(".ff-pill").First(c => c.GetAttribute("aria-label")!.StartsWith("Role")).Click();
    }

    [Fact]
    public void Actual_DrawsTheSourceFilterWithAllThreeOn_AndEveryRowShows()
    {
        var cut = RenderSourced();
        cut.WaitForAssertion(() => Assert.Contains("Заняття простору", cut.Markup));

        Assert.Contains("Моє заняття", cut.Markup);
        Assert.Contains("Заняття викладача", cut.Markup);
        OpenSource(cut);
        var chips = cut.FindAll(".ff-chip");
        Assert.Equal(3, chips.Count);
        Assert.All(chips, c => Assert.Equal("true", c.GetAttribute("aria-checked")));
    }

    [Fact]
    public void TurningTheFollowedTeachersOff_HidesTheirClasses_AndAllBringsThemBack()
    {
        var cut = RenderSourced();
        cut.WaitForAssertion(() => Assert.Contains("Заняття простору", cut.Markup));
        OpenSource(cut);

        cut.FindAll(".ff-chip")[1].Click();

        cut.WaitForAssertion(() => Assert.DoesNotContain("Заняття викладача", cut.Markup));
        Assert.Contains("Моє заняття", cut.Markup);
        Assert.Contains("Заняття простору", cut.Markup);
        Assert.Contains("My events, Favorite spaces", cut.Find(".fd-filter-line").TextContent);

        cut.Find(".ff-pop-all").Click();

        cut.WaitForAssertion(() => Assert.Contains("Заняття викладача", cut.Markup));
    }

    [Fact]
    public void MineAlone_KeepsOnlyTheViewersOwnRows_AndResetPutsAllBack()
    {
        var cut = RenderSourced();
        cut.WaitForAssertion(() => Assert.Contains("Заняття простору", cut.Markup));
        OpenSource(cut);

        cut.FindAll(".ff-chip")[1].Click();
        cut.FindAll(".ff-chip")[2].Click();

        cut.WaitForAssertion(() => Assert.DoesNotContain("Заняття простору", cut.Markup));
        Assert.Contains("Моє заняття", cut.Markup);
        Assert.DoesNotContain("Заняття викладача", cut.Markup);

        cut.Find(".fd-filter-line button").Click();

        cut.WaitForAssertion(() => Assert.Contains("Заняття простору", cut.Markup));
        Assert.Contains("Заняття викладача", cut.Markup);
    }

    [Fact]
    public void AnotherCell_DoesNotDrawTheSourceFilter()
    {
        var cut = RenderFeed(FeedGroupPolicy.StudioId, new StubActionItems([]), items: [Row("Клас", CalendarEventSource.Own, 2)]);
        cut.WaitForAssertion(() => Assert.Contains("Клас", cut.Markup));


        Assert.DoesNotContain(cut.FindAll(".ff-pill"), c => c.GetAttribute("aria-label")!.StartsWith("Role"));
    }

    private ValueTask InboxChangedFor(Guid actor) => LiveBroker.PublishAsync(
        FlowOS.BuildingBlocks.Application.LiveSignals.LiveSignalScope.ForActor(new PlatformActorId(actor)),
        new FlowOS.BuildingBlocks.Application.LiveSignals.LiveSignal(FlowOS.BuildingBlocks.Application.LiveSignals.LiveSignalKind.InboxChanged, Guid.NewGuid()),
        CancellationToken.None);

    // QA #8068 (2): the ear used to mount only after a successful first read, so a read that failed once could never recover by signal.
    [Fact]
    public async Task AFailedFirstRead_LeavesTheBlockOut_AndTheNextSignalBringsIt()
    {
        var actor = Guid.NewGuid();
        var client = new SequencedActionItems(() => throw new InvalidOperationException("boom"), () => Task.FromResult<IReadOnlyList<ActionItemRow>>([OpenRow("Ранкова хатха")]));
        var cut = RenderFeed(FeedGroupPolicy.ActualId, client, actor);

        cut.WaitForAssertion(() => Assert.Equal(1, client.Calls));
        Assert.Empty(cut.FindAll("[data-testid=needs-action]"));

        await InboxChangedFor(actor);

        cut.WaitForAssertion(() => Assert.Equal("Ранкова хатха", cut.Find(".na-name").TextContent));
    }

    private ValueTask ActionItemChangedFor(FlowOS.BuildingBlocks.Application.LiveSignals.LiveSignalScope scope) => LiveBroker.PublishAsync(
        scope,
        new FlowOS.BuildingBlocks.Application.LiveSignals.LiveSignal(FlowOS.BuildingBlocks.Application.LiveSignals.LiveSignalKind.ActionItemChanged, Guid.NewGuid()),
        CancellationToken.None);

    // #8467 — an item closed elsewhere (another device, the seal, the expiry sweep) leaves the open feed with no navigation.
    [Fact]
    public async Task AnItemClosedElsewhere_LeavesTheOpenFeed_OnItsActionItemChangedSignal()
    {
        var actor = Guid.NewGuid();
        var client = new SequencedActionItems(
            () => Task.FromResult<IReadOnlyList<ActionItemRow>>([OpenRow("Ранкова хатха")]),
            () => Task.FromResult<IReadOnlyList<ActionItemRow>>([]));
        var cut = RenderFeed(FeedGroupPolicy.ActualId, client, actor);
        cut.WaitForAssertion(() => Assert.Equal("Ранкова хатха", cut.Find(".na-name").TextContent));

        await ActionItemChangedFor(FlowOS.BuildingBlocks.Application.LiveSignals.LiveSignalScope.ForActor(new PlatformActorId(actor)));

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".na-row")));
    }

    // #9427 — a space's item reaches an administrator through their own actor scope; the tenant scope, which a student of the studio hears too, is not listened to.
    [Fact]
    public async Task ASpacesItemClosing_ReReadsTheAdministratorsFeed_ThroughTheirOwnScope()
    {
        var actor = Guid.NewGuid();
        var client = new SequencedActionItems(
            () => Task.FromResult<IReadOnlyList<ActionItemRow>>([OpenRow("Ранкова хатха")]),
            () => Task.FromResult<IReadOnlyList<ActionItemRow>>([]));
        var cut = RenderFeed(FeedGroupPolicy.ActualId, client, actor);
        cut.WaitForAssertion(() => Assert.Equal("Ранкова хатха", cut.Find(".na-name").TextContent));

        await ActionItemChangedFor(FlowOS.BuildingBlocks.Application.LiveSignals.LiveSignalScope.ForActor(new PlatformActorId(actor)));

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".na-row")));
    }

    // D41-L1: an item that arrives while the page is open is announced politely; the first read is not news.
    [Fact]
    public async Task ANewItemAfterASignal_IsAnnounced_ButTheFirstReadIsNot()
    {
        var actor = Guid.NewGuid();
        var client = new SequencedActionItems(
            () => Task.FromResult<IReadOnlyList<ActionItemRow>>([OpenRow("Ранкова хатха")]),
            () => Task.FromResult<IReadOnlyList<ActionItemRow>>([OpenRow("Ранкова хатха"), OpenRow("Вечірня")]));
        var cut = RenderFeed(FeedGroupPolicy.ActualId, client, actor);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".na-row")));
        var notices = Services.GetRequiredService<ShellNotices>();
        Assert.Null(notices.Announcement);

        await InboxChangedFor(actor);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".na-row").Count));
        Assert.NotNull(notices.Announcement);
    }

    [Fact]
    public async Task ASignalOnTheTenantScope_IsNotHeard()
    {
        var client = new SequencedActionItems(
            () => Task.FromResult<IReadOnlyList<ActionItemRow>>([OpenRow("Ранкова хатха")]),
            () => Task.FromResult<IReadOnlyList<ActionItemRow>>([]));
        var cut = RenderFeed(FeedGroupPolicy.ActualId, client);
        cut.WaitForAssertion(() => Assert.Equal("Ранкова хатха", cut.Find(".na-name").TextContent));

        await ActionItemChangedFor(FlowOS.BuildingBlocks.Application.LiveSignals.LiveSignalScope.ForTenant(new TenantId(TenantGuid)));
        await Task.Delay(300);

        Assert.Single(cut.FindAll(".na-row"));
    }

    // The slower, older read must not overwrite the newer rows.
    [Fact]
    public async Task TheNewestReadWins_WhenAnOlderOneLandsLater()
    {
        var actor = Guid.NewGuid();
        var older = new TaskCompletionSource<IReadOnlyList<ActionItemRow>>();
        var client = new SequencedActionItems(() => older.Task, () => Task.FromResult<IReadOnlyList<ActionItemRow>>([OpenRow("Новіша")]));
        var cut = RenderFeed(FeedGroupPolicy.ActualId, client, actor);
        cut.WaitForAssertion(() => Assert.Equal(1, client.Calls));

        await InboxChangedFor(actor);
        cut.WaitForAssertion(() => Assert.Equal("Новіша", cut.Find(".na-name").TextContent));

        older.SetResult([OpenRow("Старіша")]);
        // The page has been awaiting `older` since that read began, so the continuation that would apply it is queued on the dispatcher by the time SetResult returns; an empty InvokeAsync
        // queues behind it. The order is the dispatcher's, not a clock's (#8754).
        await cut.InvokeAsync(() => { });

        Assert.Equal("Новіша", cut.Find(".na-name").TextContent);
    }

    private static ActionItemRow OpenRow(string title) =>
        new(new ActionItemDto(
                Guid.NewGuid(), ActionItemType.MarkAttendance, ActionItemSubjectKind.Slot, Guid.NewGuid(), null,
                DateTimeOffset.UtcNow.AddHours(-3), DateTimeOffset.UtcNow.AddHours(-3), ActionItemStatus.Open, null, false, null),
            title, null);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(string cell, IActionItemsClient actions, Guid? actor = null, IReadOnlyList<IEventFeedItem>? items = null)
    {
        var actorId = actor ?? Guid.NewGuid();
        Services.AddScoped<IActiveFeedStore>(_ => new CellStore(cell, items ?? []));
        Services.AddScoped<IActionItemsClient>(_ => actions);
        Services.AddSingleton<IFeedAssistProvider>(new NullAssist());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, actorId.ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
        ], "test"));

        // The ear of the block listens for THIS person's signals, so the circuit must know who is signed in.
        Services.AddSingleton(new FlowOS.Web.LiveSignals.CircuitLiveSignals(
            LiveBroker, new FixedAuthStateProvider(Task.FromResult(new AuthenticationState(user))),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<FlowOS.Web.LiveSignals.CircuitLiveSignals>.Instance));

        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/feed?group={cell}");

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());
    }

    // Answers each call from its own step, in order; the last step repeats.
    private sealed class SequencedActionItems(params Func<Task<IReadOnlyList<ActionItemRow>>>[] steps) : IActionItemsClient
    {
        public Task<IReadOnlyList<FlowOS.Web.Notifications.ActionItems.ActionItemRow>> GetClosedAsync(Guid actorId, int take, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Notifications.ActionItems.ActionItemRow>>([]);
        public int Calls { get; private set; }

        public Task<IReadOnlyList<ActionItemRow>> GetOpenAsync(Guid actorId, CancellationToken cancellationToken)
            => steps[Math.Min(Calls++, steps.Length - 1)]();

        public Task<bool> DismissAsync(Guid actorId, Guid itemId, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private sealed class StubActionItems(IReadOnlyList<ActionItemRow> rows) : IActionItemsClient
    {
        public Task<IReadOnlyList<FlowOS.Web.Notifications.ActionItems.ActionItemRow>> GetClosedAsync(Guid actorId, int take, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Notifications.ActionItems.ActionItemRow>>([]);
        public Task<IReadOnlyList<ActionItemRow>> GetOpenAsync(Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult(rows);

        public Task<bool> DismissAsync(Guid actorId, Guid itemId, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    // One empty cell of the requested id: the block's presence depends on WHICH cell is lit, not on what its rows are.
    private sealed class CellStore(string cellId, IReadOnlyList<IEventFeedItem> items) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
        {
            var role = cellId == FeedGroupPolicy.ActualId ? FeedRole.Student : FeedRole.Host;
            return Task.FromResult<IReadOnlyList<FeedGroup>>([
                new FeedGroup(cellId, "Feed.GroupStudio", false, role, (_, _) => Task.FromResult(items)),
            ]);
        }
    }

    private sealed class NullAssist : IFeedAssistProvider
    {
        public FeedAssistSet? GetAssist(FeedRole role, string feedGroupId, FeedAssistContext context, FeedEmptyReason reason = FeedEmptyReason.Unknown) => null;
    }

    private sealed class NullStudentClient : IStudentClient
    {
        public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<StudentProfileDto?>(null);
        public Task<StudentProfileDto> SetDisciplinePreferencesAsync(PlatformActorId actorId, string displayName, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<StudentProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }
}
