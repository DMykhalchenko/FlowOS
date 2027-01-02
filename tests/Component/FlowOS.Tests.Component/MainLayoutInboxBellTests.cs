using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components.Layout;
using FlowOS.Web.Conversations;
using FlowOS.Web.LiveSignals;
using FlowOS.Web.Notifications;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// DEC-389 (#9140; was #7459 A6, step 4d) — the bell counts the unread events and the envelope beside it the unread conversations, each moves on its own
// signal, the events are marked read only when the events page opens, and on a phone the conversation screen has the screen to itself (the nav-dock steps aside).
public sealed class MainLayoutInboxBellTests : FlowOSTestContext
{
    private static readonly Guid Actor = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Studio = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private readonly LiveSignalBroker _broker = new(NullLogger<LiveSignalBroker>.Instance);
    private readonly IPersonalNotificationsClient _events = Substitute.For<IPersonalNotificationsClient>();
    private readonly FakeConversations _conversations = new();
    private readonly ClaimsPrincipal _user = new(new ClaimsIdentity(
        [new Claim("platform_actor_id", Actor.ToString()), new Claim("tenant_id", Studio.ToString())], "test"));

    public MainLayoutInboxBellTests()
    {
        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");
        _events.GetMyUnreadCountAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(NotificationsAdminResult<int>.Success(EventsUnread)));
        _events.MarkMyNotificationsReadAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(NotificationsAdminResult<bool>.Success(true)));
        Services.AddSingleton(_events);
        Services.AddSingleton<IConversationsClient>(_conversations);
        Services.AddSingleton<ILiveSignals>(_broker);
        Services.AddSingleton(new CircuitLiveSignals(_broker, new FixedUser(_user), NullLogger<CircuitLiveSignals>.Instance));
    }

    private int EventsUnread { get; set; }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderShell() =>
        Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(x => x.Value, Task.FromResult(new AuthenticationState(_user)))
            .AddChildContent<MainLayout>(l => l.Add(x => x.Body, (RenderFragment)(b => b.AddContent(0, "Page body")))));

    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    private static string BadgeOf(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string href) =>
        cut.Find($".flow-header a[href='{href}']").ParentElement!.QuerySelector(".flow-notification-badge")?.TextContent.Trim() ?? string.Empty;

    [Fact]
    public void TheBellCountsTheEvents_AndTheEnvelopeTheUnreadConversations_EachOnItsOwn()
    {
        EventsUnread = 2;
        _conversations.Unread = 3;

        var cut = RenderShell();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("2", BadgeOf(cut, "/me/notifications"));
            Assert.Contains("2", cut.Find(".flow-header a[href='/me/notifications']").GetAttribute("aria-label"));
            Assert.Equal("3", BadgeOf(cut, "/me/messages"));
            Assert.Contains("3", cut.Find(".flow-header a[href='/me/messages']").GetAttribute("aria-label"));
        });
    }

    [Theory]
    [InlineData("/me/notifications", "/me/notifications")]
    [InlineData("/me/messages", "/me/messages")]
    [InlineData("/me/messages/c/44444444-4444-4444-4444-444444444444", "/me/messages")]
    public void TheKeyOfTheOpenPageIsCurrent_AndTheOtherIsNot(string path, string current)
    {
        Nav.NavigateTo(path);

        var cut = RenderShell();

        foreach (var href in new[] { "/me/notifications", "/me/messages" })
        {
            var key = cut.Find($".flow-header a[href='{href}']");
            Assert.Equal(href == current ? "page" : null, key.GetAttribute("aria-current"));
        }
    }

    [Fact]
    public void WhenNeitherHasAnythingUnread_NoBadgeIsShown()
    {
        var cut = RenderShell();

        cut.WaitForAssertion(() => Assert.Contains("Page body", cut.Markup));
        Assert.Empty(cut.FindAll(".flow-notification-badge"));
    }

    [Fact]
    public void TheConversationCountIsAskedForThePersonAndTheirSpace()
    {
        RenderShell();

        Assert.True(SpinWait.SpinUntil(() => _conversations.LastAsked is not null, TimeSpan.FromSeconds(5)));
        Assert.Equal(Actor, _conversations.LastAsked!.Value.Actor);
        Assert.Equal([Studio], _conversations.LastAsked.Value.Spaces.ToArray());
    }

    [Fact]
    public async Task AMessageSignal_MovesTheBadgeWithoutWaitingForThePoll()
    {
        var cut = RenderShell();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".flow-notification-badge")));

        _conversations.Unread = 4;
        await _broker.PublishAsync(
            LiveSignalScope.ForActor(new PlatformActorId(Actor)), new LiveSignal(LiveSignalKind.ConversationMessage, Guid.NewGuid()), CancellationToken.None);

        cut.WaitForAssertion(() => Assert.Equal("4", BadgeOf(cut, "/me/messages")));
    }

    [Fact]
    public void OpeningTheEventsPage_MarksTheEventsRead()
    {
        var cut = RenderShell();
        cut.WaitForAssertion(() => Assert.Contains("Page body", cut.Markup));

        Nav.NavigateTo("/me/notifications");

        cut.WaitForAssertion(() => _events.Received(1).MarkMyNotificationsReadAsync(Actor, Arg.Any<CancellationToken>()));
    }

    [Theory]
    [InlineData("/me/messages")]
    [InlineData("/me/messages/c/44444444-4444-4444-4444-444444444444")]
    public async Task OpeningTheMessagesOrAConversation_DoesNotClearTheEvents(string path)
    {
        var cut = RenderShell();
        cut.WaitForAssertion(() => Assert.Contains("Page body", cut.Markup));

        Nav.NavigateTo(path);
        await Task.Delay(300);

        await _events.DidNotReceive().MarkMyNotificationsReadAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void OnTheConversationRoute_TheShellSaysSo_SoThePhoneCanLetTheDockStepAside()
    {
        Nav.NavigateTo("/me/messages/c/44444444-4444-4444-4444-444444444444");

        var cut = RenderShell();

        Assert.Contains("flow-shell--convo", cut.Find(".flow-shell").ClassName);
        Assert.NotNull(cut.Find(".dock-wrap"));
    }

    // Boards ChatTeacher / ChatNewEmpty / NewChat (owner 03.11): a new chat with someone, or with a space, is a full-screen conversation like any other; the BARE picker `/c/new` is not one — it stays in the shell with its dock.
    [Theory]
    [InlineData("/me/messages/c/new?with=55555555-5555-5555-5555-555555555555&as=33333333-3333-3333-3333-333333333333", true)]
    [InlineData("/me/messages/c/new?space=33333333-3333-3333-3333-333333333333", true)]
    [InlineData("/me/messages/c/new?team=33333333-3333-3333-3333-333333333333", true)]
    // #11569: the support thread before its first message — the person's own, and the one of a space they act for — is a full-screen conversation too.
    [InlineData("/me/messages/c/new?support=1", true)]
    [InlineData("/me/messages/c/new?support=1&as=33333333-3333-3333-3333-333333333333", true)]
    // An unrelated parameter does not make the picker a conversation, and a parameter name that only CONTAINS one of ours is not one of ours.
    [InlineData("/me/messages/c/new?as=33333333-3333-3333-3333-333333333333", false)]
    [InlineData("/me/messages/c/new?workspace=1&nosupport=1", false)]
    [InlineData("/me/messages/c/new", false)]
    [InlineData("/me/messages/c/new/", false)]
    [InlineData("/me/messages", false)]
    public void ANewChatIsAConversation_TheBarePickerIsNot(string route, bool isConversation)
    {
        Nav.NavigateTo(route);

        var cut = RenderShell();

        Assert.Equal(isConversation, cut.Find(".flow-shell").ClassList.Contains("flow-shell--convo"));
    }

    [Fact]
    public void OnTheListAndOnOtherPages_TheShellDoesNotSayIt()
    {
        Nav.NavigateTo("/me/notifications");

        var cut = RenderShell();

        Assert.DoesNotContain("flow-shell--convo", cut.Find(".flow-shell").ClassName);
    }

    internal sealed class FixedUser(ClaimsPrincipal user) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(user));
    }

    internal sealed class FakeConversations : IConversationsClient
    {
        public Task<ConversationsResult<IReadOnlyList<ChatSearchHit>>> SearchAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, Guid conversationId, string? text, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<IReadOnlyList<ChatSearchHit>>.Success([]));

        public Task<ConversationsResult<IReadOnlyList<NewChatCandidate>>> ListNewChatCandidatesAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<IReadOnlyList<NewChatCandidate>>.Success([]));

        public Task<ConversationsResult<NewConversationView>> PrepareNewWithSpaceAsync(Guid actorId, Guid counterpartSpaceId, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<NewConversationView>.NotFound());

        public Task<ConversationsResult<NewConversationView>> PrepareNewSupportAsync(Guid actorId, Guid? actingForSpaceId, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<NewConversationView>.NotFound());

        public Task<ConversationsResult<Guid>> SendToSupportAsync(Guid actorId, Guid? actingForSpaceId, string? text, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<Guid>.NotFound());

        public Task<ConversationsResult<Guid>> StartWithSpaceAsync(Guid actorId, Guid counterpartSpaceId, string? text, ConversationContextRef? context, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<Guid>.NotFound());

        public Task<ConversationsResult<NewConversationView>> PrepareNewAsync(Guid actorId, Guid? actingForSpaceId, Guid counterpartPersonId, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<NewConversationView>.NotFound());

        public Task<ConversationsResult<Guid>> StartAsync(Guid actorId, Guid? actingForSpaceId, Guid counterpartPersonId, string? text, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<Guid>.NotFound());

        public int Unread { get; set; }
        public (Guid Actor, IReadOnlyCollection<Guid> Spaces)? LastAsked { get; private set; }

        public Task<ConversationsResult<int>> UnreadAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken)
        {
            LastAsked = (actorId, spaceIds);
            return Task.FromResult(ConversationsResult<int>.Success(Unread));
        }

        public Task<ConversationsResult<IReadOnlyList<ConversationRow>>> ListAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<IReadOnlyList<ConversationRow>>.Success([]));

        public Task<ConversationsResult<ConversationThread>> OpenAsync(
            Guid actorId, IReadOnlyCollection<Guid> spaceIds, Guid conversationId, string? olderThanToken, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<ConversationThread>.NotFound());

        public Task<ConversationsResult<Guid>> SendAsync(Guid actorId, Guid? actingForSpaceId, Guid conversationId, string? text, FlowOS.Web.Conversations.ConversationContextRef? context, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<Guid>.NotFound());

        public Task<ConversationsResult<Guid>> ReportAsync(
            Guid actorId, Guid? actingForSpaceId, Guid conversationId, Guid? messageId, FlowOS.Modules.Conversations.Domain.ValueObjects.MessageReportReason reason, string? details, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<Guid>.NotFound());

        public Task<ConversationsResult<bool>> SetBlockedAsync(Guid actorId, Guid? actingForSpaceId, Guid conversationId, bool blocked, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<bool>.NotFound());

        public Task<ConversationsResult<bool>> MarkReadAsync(Guid actorId, Guid? actingForSpaceId, Guid conversationId, DateTimeOffset readUpTo, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<bool>.NotFound());
    }
}
