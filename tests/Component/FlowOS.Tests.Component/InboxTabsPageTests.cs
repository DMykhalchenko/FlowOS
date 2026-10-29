using System.Security.Claims;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Components.Pages.Notifications;
using FlowOS.Web.Conversations;
using FlowOS.Web.Notifications;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #7459 (A6) — the two tabs of «Вхідні»: it opens on «Повідомлення», `?tab=events` opens «Події», the unread number is in the title of
// «Повідомлення» and absent at zero (D29-E6), and it keeps counting while «Події» is open (both panels are mounted).
public sealed class InboxTabsPageTests : FlowOSTestContext
{
    private static readonly Guid Actor = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private readonly CountingClient _conversations = new();

    public InboxTabsPageTests()
    {
        Services.AddSingleton<IConversationsClient>(_conversations);
        Services.AddSingleton<IPersonalNotificationsClient>(new OneUnreadNotification());
    }

    private static ConversationRow Row(int unread) => new(
        Guid.NewGuid(), ConversationCounterpartKind.Person, Guid.NewGuid(), "Ірина Мороз", ConversationRelation.None, null, null,
        DateTimeOffset.UtcNow, unread, false, null);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(string? query = null)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "Student"), new Claim("platform_actor_id", Actor.ToString())], "test"));
        if (query is not null)
            Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/notifications?{query}");

        return Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(x => x.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<NotificationsPage>());
    }

    private static bool IsShown(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string panelId) =>
        cut.Find($"#{panelId}").GetAttribute("hidden") is null;

    [Fact]
    public void ItOpensOnMessages_AndNamesTheInboxAsTheTitle()
    {
        var cut = RenderPage();

        Assert.Equal("Inbox", cut.Find("h1").TextContent);
        Assert.True(IsShown(cut, "mn-panel-messages"));
        Assert.False(IsShown(cut, "mn-panel-events"));
        Assert.Equal("true", cut.Find("#mn-tab-messages").GetAttribute("aria-selected"));
        Assert.Equal("false", cut.Find("#mn-tab-events").GetAttribute("aria-selected"));
    }

    [Fact]
    public void ATabQueryOfEvents_OpensTheEventsTab()
    {
        var cut = RenderPage("tab=events");

        Assert.True(IsShown(cut, "mn-panel-events"));
        Assert.False(IsShown(cut, "mn-panel-messages"));
        Assert.Equal("true", cut.Find("#mn-tab-events").GetAttribute("aria-selected"));
    }

    [Fact]
    public void ClickingATab_SwitchesThePanel_AndTheUrlFollows()
    {
        var cut = RenderPage();
        var nav = Services.GetRequiredService<NavigationManager>();

        cut.Find("#mn-tab-events").Click();

        Assert.True(IsShown(cut, "mn-panel-events"));
        Assert.Contains("tab=events", nav.Uri);

        cut.Find("#mn-tab-messages").Click();

        Assert.True(IsShown(cut, "mn-panel-messages"));
        Assert.DoesNotContain("tab=", nav.Uri);
    }

    [Fact]
    public void TheUnreadNumberIsInTheTabTitle_CountingConversations_AndStaysWhileEventsIsOpen()
    {
        _conversations.Rows = [Row(4), Row(1), Row(0)];

        var cut = RenderPage("tab=events");

        cut.WaitForAssertion(() => Assert.Contains("· 2", cut.Find("#mn-tab-messages").TextContent));
    }

    [Fact]
    public void AtZeroUnread_NoNumberIsShown()
    {
        _conversations.Rows = [Row(0)];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ib-row")));
        Assert.Empty(cut.FindAll("#mn-tab-messages .mn-tab-count"));
        Assert.Equal("Messages", cut.Find("#mn-tab-messages").TextContent.Trim());
    }

    [Fact]
    public void TheEventsTabCarriesItsOwnUnreadNumber_CountingUnreadEvents()
    {
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("· 1", cut.Find("#mn-tab-events").TextContent));
    }

    [Fact]
    public void AtZeroUnreadEvents_TheEventsTabShowsNoNumber()
    {
        Services.AddSingleton<IPersonalNotificationsClient>(new NoNotifications());

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal("Events", cut.Find("#mn-tab-events").TextContent.Trim()));
    }

    [Fact]
    public void MarkAllRead_BelongsToTheEventsTab_NotToTheMessages()
    {
        var onMessages = RenderPage();
        Assert.Empty(onMessages.FindAll("button.mn-mark-all"));

        var onEvents = RenderPage("tab=events");
        Assert.Single(onEvents.FindAll("button.mn-mark-all"));
    }

    [Fact]
    public void OnlyTheSelectedTabIsInTheTabOrder_AndTheArrowsMoveBetweenThem()
    {
        var cut = RenderPage();
        Assert.Equal("0", cut.Find("#mn-tab-messages").GetAttribute("tabindex"));
        Assert.Equal("-1", cut.Find("#mn-tab-events").GetAttribute("tabindex"));

        cut.Find("[role=tablist]").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "ArrowRight" });

        Assert.True(IsShown(cut, "mn-panel-events"));
        Assert.Equal("-1", cut.Find("#mn-tab-messages").GetAttribute("tabindex"));
        Assert.Equal("0", cut.Find("#mn-tab-events").GetAttribute("tabindex"));

        cut.Find("[role=tablist]").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Home" });
        Assert.True(IsShown(cut, "mn-panel-messages"));

        cut.Find("[role=tablist]").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "End" });
        Assert.True(IsShown(cut, "mn-panel-events"));
    }

    [Fact]
    public void AKeyThatIsNotATabKey_ChangesNothing()
    {
        var cut = RenderPage();

        cut.Find("[role=tablist]").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "a" });

        Assert.True(IsShown(cut, "mn-panel-messages"));
    }

    private sealed class CountingClient : IConversationsClient
    {
        public Task<ConversationsResult<NewConversationView>> PrepareNewAsync(Guid actorId, Guid? actingForSpaceId, Guid counterpartPersonId, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<NewConversationView>.NotFound());

        public Task<ConversationsResult<Guid>> StartAsync(Guid actorId, Guid? actingForSpaceId, Guid counterpartPersonId, string? text, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<Guid>.NotFound());

        public IReadOnlyList<ConversationRow> Rows { get; set; } = [];

        public Task<ConversationsResult<IReadOnlyList<ConversationRow>>> ListAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<IReadOnlyList<ConversationRow>>.Success(Rows));

        public Task<ConversationsResult<int>> UnreadAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<int>.Success(Rows.Count(r => r.UnreadCount > 0)));

        public Task<ConversationsResult<ConversationThread>> OpenAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, Guid conversationId, string? olderThanToken, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<ConversationThread>.NotFound());

        public Task<ConversationsResult<Guid>> SendAsync(Guid actorId, Guid? actingForSpaceId, Guid conversationId, string? text, FlowOS.Web.Conversations.ConversationContextRef? context, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<Guid>.NotFound());

        public Task<ConversationsResult<bool>> MarkReadAsync(Guid actorId, Guid? actingForSpaceId, Guid conversationId, DateTimeOffset readUpTo, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<bool>.NotFound());
    }

    private sealed class OneUnreadNotification : IPersonalNotificationsClient
    {
        public Task<NotificationsAdminResult<IReadOnlyList<NotificationDto>>> GetMyNotificationsAsync(Guid actorId, CancellationToken cancellationToken) =>
            Task.FromResult(NotificationsAdminResult<IReadOnlyList<NotificationDto>>.Success(
            [
                new NotificationDto(Guid.NewGuid(), NotificationChannel.Email.ToString(), "booking.confirmed", $"actor:{actorId}", "booking:1", "Requested", DateTimeOffset.UtcNow, IsRead: false)
            ]));

        public Task<NotificationsAdminResult<int>> GetMyUnreadCountAsync(Guid actorId, CancellationToken cancellationToken) =>
            Task.FromResult(NotificationsAdminResult<int>.Success(1));

        public Task<NotificationsAdminResult<bool>> MarkMyNotificationsReadAsync(Guid actorId, CancellationToken cancellationToken) =>
            Task.FromResult(NotificationsAdminResult<bool>.Success(true));

        public Task<NotificationsAdminResult<bool>> MarkOneReadAsync(Guid actorId, Guid notificationId, CancellationToken cancellationToken) =>
            Task.FromResult(NotificationsAdminResult<bool>.Success(true));
    }

    private sealed class NoNotifications : IPersonalNotificationsClient
    {
        public Task<NotificationsAdminResult<IReadOnlyList<NotificationDto>>> GetMyNotificationsAsync(Guid actorId, CancellationToken cancellationToken) =>
            Task.FromResult(NotificationsAdminResult<IReadOnlyList<NotificationDto>>.Success([]));

        public Task<NotificationsAdminResult<int>> GetMyUnreadCountAsync(Guid actorId, CancellationToken cancellationToken) =>
            Task.FromResult(NotificationsAdminResult<int>.Success(0));

        public Task<NotificationsAdminResult<bool>> MarkMyNotificationsReadAsync(Guid actorId, CancellationToken cancellationToken) =>
            Task.FromResult(NotificationsAdminResult<bool>.Success(true));

        public Task<NotificationsAdminResult<bool>> MarkOneReadAsync(Guid actorId, Guid notificationId, CancellationToken cancellationToken) =>
            Task.FromResult(NotificationsAdminResult<bool>.Success(true));
    }
}
