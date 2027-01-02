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

// DEC-389 (#9140) — «Вхідні» and its two tabs are gone: the bell opens «Події» (/me/notifications), the envelope opens «Повідомлення» (/me/messages), and a link to
// the old conversation routes lands on the new ones. The counts of the two keys are the shell's (MainLayoutInboxBellTests); these are the pages.
public sealed class InboxSplitPagesTests : FlowOSTestContext
{
    private static readonly Guid Actor = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static readonly DateTimeOffset Moment = new(2026, 10, 29, 12, 0, 0, TimeSpan.Zero);

    private readonly CountingClient _conversations = new();

    public InboxSplitPagesTests()
    {
        Services.AddSingleton<IConversationsClient>(_conversations);
        Services.AddSingleton<IPersonalNotificationsClient>(new OneUnreadNotification());
        JSInterop.Mode = JSRuntimeMode.Loose;
        // #7505 — the open conversation restores its draft through the store; loose JS answers nothing, so there is no draft.
        Services.AddScoped<FlowOS.Web.Drafts.IDraftStore, FlowOS.Web.Drafts.DraftStore>();
    }

    private static ConversationRow Row(int unread) => new(
        Guid.NewGuid(), ConversationCounterpartKind.Person, Guid.NewGuid(), "Ірина Мороз", ConversationRelation.None, null, null,
        Moment, unread, false, null);

    private static readonly Guid Space = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage<TPage>(Action<ComponentParameterCollectionBuilder<TPage>>? parameters = null, bool actingForASpace = false)
        where TPage : IComponent
    {
        List<Claim> claims = [new Claim(ClaimTypes.Name, "Student"), new Claim("platform_actor_id", Actor.ToString())];
        if (actingForASpace)
            claims.Add(new Claim("tenant_id", Space.ToString()));
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(x => x.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<TPage>(parameters ?? (_ => { })));
    }

    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    [Fact]
    public void TheEventsPage_IsTitledEvents_AndHasNoTabsAndNoConversations()
    {
        _conversations.Rows = [Row(2)];

        var cut = RenderPage<NotificationsPage>();

        Assert.Equal("Events", cut.Find("h1").TextContent);
        Assert.Empty(cut.FindAll("[role=tablist]"));
        Assert.Empty(cut.FindAll(".ib-row"));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".mn-card")));
    }

    [Fact]
    public void MarkAllRead_IsOnTheEventsPage_WhileSomethingIsUnread()
    {
        var cut = RenderPage<NotificationsPage>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.mn-mark-all")));
    }

    [Fact]
    public void TheMessagesPage_IsTitledMessages_ListsTheConversations_AndHasNoTabs()
    {
        _conversations.Rows = [Row(4), Row(0)];

        var cut = RenderPage<MessagesPage>();

        Assert.Equal("Messages", cut.Find("h1").TextContent);
        Assert.Empty(cut.FindAll("[role=tablist]"));
        Assert.Empty(cut.FindAll("button.mn-mark-all"));
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ib-row:not(.ib-row--support)").Count));
    }

    // DEC-425: the support row links to `/me/messages/c/new?support=1`; a bool query parameter would not parse «1» and the page threw (found live, #11550).
    [Fact]
    public void TheSupportAddress_WithSupportEqualsOne_OpensTheSupportPaneAndDoesNotThrow()
    {
        Nav.NavigateTo("/me/messages/c/new?support=1");

        var cut = RenderPage<MessagesPage>();

        Assert.Contains("ms-shell--convo", cut.Find(".ms-shell").ClassName);
        Assert.DoesNotContain("ms-shell--pick", cut.Find(".ms-shell").ClassName, StringComparison.Ordinal);
    }

    // #12156: the address a teacher lands on after «Відгукнутися» carries `card` and `d`; the page must hand their VALUES on (it handed on the words «Card» and «Discipline» until this was found live).
    [Fact]
    public void TheAddressAfterAnsweringARequest_HandsTheCardAndTheDisciplineOn_SoTheProfileChipAndTheFirstLineAreThere()
    {
        _conversations.PrepareWithSpace = ConversationsResult<NewConversationView>.Success(new NewConversationView(null, "Простір Дихання", null));
        _conversations.OwnCard = new TeacherCard("Олена Коваль", "olena", ["Звукотерапія"], "Київ");
        Nav.NavigateTo($"/me/messages/c/new?space={Space}&card=teacher&d=Звукотерапія");

        var cut = RenderPage<MessagesPage>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=seek-response-card]")));
        var field = cut.Find("textarea.ic-field");
        Assert.Contains("звукотерапія", field.GetAttribute("value") ?? field.TextContent);
    }

    [Fact]
    public void AnOpenConversation_IsMarkedOnTheShell_SoAPhoneShowsItInsteadOfTheList()
    {
        var conversation = Guid.NewGuid();
        Nav.NavigateTo($"/me/messages/c/{conversation}");

        var cut = RenderPage<MessagesPage>(p => p.Add(x => x.ConversationId, conversation));

        Assert.Contains("ms-shell--convo", cut.Find(".ms-shell").ClassName);
    }

    [Fact]
    public void ATeamChatId_OpensTheTeamPane_AndAnyOtherIdTheConversation()
    {
        var chat = Guid.NewGuid();
        var team = new FakeTeamChatClient();
        team.Threads[chat] = new TeamChatThread(chat, Guid.NewGuid(), "Простір", null, 2, [], [], false, null, 0);
        Services.AddSingleton<ITeamChatClient>(team);
        Nav.NavigateTo($"/me/messages/c/{chat}");

        var teamPage = RenderPage<MessagesPage>(p => p.Add(x => x.ConversationId, chat));

        teamPage.WaitForAssertion(() => Assert.NotEmpty(teamPage.FindAll(".tc-pane")));
        Assert.Empty(teamPage.FindAll(".ic-pane"));

        var other = Guid.NewGuid();
        var page = RenderPage<MessagesPage>(p => p.Add(x => x.ConversationId, other));

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".ic-pane")));
        Assert.Empty(page.FindAll(".tc-pane"));
    }

    [Fact]
    public void ABareMessagesList_IsTheIdleShell_WithAPaneThatSaysWhereAConversationOpens()
    {
        var cut = RenderPage<MessagesPage>();

        // Board DeskInboxEmpty: the list column and a waiting pane on a wide screen (CSS shows it only there); never the picker.
        Assert.Contains("ms-shell--idle", cut.Find(".ms-shell").ClassName);
        Assert.DoesNotContain("ms-shell--pick", cut.Find(".ms-shell").ClassName);
        Assert.Equal("A conversation opens here", cut.Find(".ms-detail--wait .ms-wait").TextContent);
    }

    [Fact]
    public void AnOpenConversation_IsNotIdle_AndHasNoWaitingPane()
    {
        var cut = RenderPage<MessagesPage>(p => p.Add(x => x.ConversationId, Guid.NewGuid()));

        Assert.DoesNotContain("ms-shell--idle", cut.Find(".ms-shell").ClassName);
        Assert.Empty(cut.FindAll(".ms-detail--wait"));
    }

    [Fact]
    public void TheOldConversationRoute_LandsOnTheNewOne()
    {
        var conversation = Guid.NewGuid();
        Nav.NavigateTo($"/me/notifications/c/{conversation}");

        RenderPage<LegacyConversationRedirect>(p => p.Add(x => x.ConversationId, conversation));

        Assert.EndsWith($"/me/messages/c/{conversation}", Nav.Uri, StringComparison.Ordinal);
    }

    [Fact]
    public void TheOldNewConversationRoute_LandsOnTheNewOne_WithTheQueryKept()
    {
        var person = Guid.NewGuid();
        var space = Guid.NewGuid();
        Nav.NavigateTo($"/me/notifications/c/new?with={person}&as={space}");

        RenderPage<LegacyConversationRedirect>();

        Assert.EndsWith($"/me/messages/c/new?with={person}&as={space}", Nav.Uri, StringComparison.Ordinal);
    }

    // #9400 (boards InboxChats / NewChat / DeskNewChat) — the pencil of the list and the picker it opens.
    private static NewChatCandidate Candidate(string name, FlowOS.BuildingBlocks.Application.Platform.SpaceWriteCandidateKind kind) =>
        new(Guid.NewGuid(), kind, name, null, null, Space);

    [Fact]
    public void TheListOfAReaderWhoActsForASpace_CarriesThePencil_ThatOpensThePicker()
    {
        var cut = RenderPage<MessagesPage>(actingForASpace: true);

        Assert.Equal("/me/messages/c/new", cut.Find("[data-testid=new-chat-key]").GetAttribute("href"));
    }

    // D52-K5e (#9772): on a phone the pencil is the dock's «Дії» key «Нове повідомлення» (the stylesheet hides the pencil there); only the LIST registers it, and only for a reader who may start a chat.
    [Fact]
    public void TheListOfAReaderWhoActsForASpace_RegistersTheDockKeyNewMessage_AndAConversationWithdrawsIt()
    {
        var list = RenderPage<MessagesPage>(actingForASpace: true);
        var dock = Services.GetRequiredService<FlowOS.Web.Components.ShellActionsState>();

        var action = Assert.Single(dock.Current!.Actions);
        Assert.Equal("New message", action.Label);
        Assert.True(action.Create);
        Assert.Equal("/me/messages/c/new", action.Href);

        list.FindComponent<MessagesPage>().Instance.Dispose();
        Assert.Null(dock.Current);

        RenderPage<MessagesPage>(p => p.Add(x => x.ConversationId, Guid.NewGuid()), actingForASpace: true);
        Assert.Null(dock.Current);
    }

    [Fact]
    public void TheListOfAReaderWhoActsForNoSpace_RegistersNoDockKey()
    {
        RenderPage<MessagesPage>();

        Assert.Null(Services.GetRequiredService<FlowOS.Web.Components.ShellActionsState>().Current);
    }

    [Fact]
    public void TheListOfAReaderWhoActsForNoSpace_HasNoPencil()
    {
        var cut = RenderPage<MessagesPage>();

        Assert.Empty(cut.FindAll("[data-testid=new-chat-key]"));
        Assert.NotNull(cut.Find(".ms-title"));
    }

    [Fact]
    public void ThePicker_ListsTeachersAndStudentsInTwoSections_EachRowOpeningTheirChatAsTheSpace()
    {
        var teacher = Candidate("Марія Бондар", FlowOS.BuildingBlocks.Application.Platform.SpaceWriteCandidateKind.Teacher);
        var student = Candidate("Ірина Шевчук", FlowOS.BuildingBlocks.Application.Platform.SpaceWriteCandidateKind.Student);
        _conversations.Candidates = [teacher, student];
        Nav.NavigateTo("/me/messages/c/new");

        var cut = RenderPage<MessagesPage>(actingForASpace: true);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=new-chat-row]").Count));
        Assert.Equal(["Teachers of the space", "Students"], cut.FindAll(".nc-section").Select(h => h.TextContent));
        Assert.Equal($"/me/messages/c/new?with={teacher.PersonId}&as={Space}", cut.FindAll("[data-testid=new-chat-row]")[0].GetAttribute("href"));
        Assert.Contains("ms-shell--pick", cut.Find(".ms-shell").ClassName);
        Assert.Empty(cut.FindAll("[data-testid=new-chat-key]"));
    }

    [Fact]
    public void ThePickerSearch_NarrowsByName_AndDropsASectionWithNoMatch()
    {
        _conversations.Candidates =
        [
            Candidate("Марія Бондар", FlowOS.BuildingBlocks.Application.Platform.SpaceWriteCandidateKind.Teacher),
            Candidate("Ірина Шевчук", FlowOS.BuildingBlocks.Application.Platform.SpaceWriteCandidateKind.Student),
        ];
        Nav.NavigateTo("/me/messages/c/new");
        var cut = RenderPage<MessagesPage>(actingForASpace: true);
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=new-chat-row]").Count));

        cut.Find("[data-testid=new-chat-search]").Input("шевч");

        var row = Assert.Single(cut.FindAll("[data-testid=new-chat-row]"));
        Assert.Contains("Ірина Шевчук", row.TextContent);
        Assert.Equal(["Students"], cut.FindAll(".nc-section").Select(h => h.TextContent));
    }

    [Fact]
    public void ThePicker_WithNoOneToWriteTo_StillSaysWhoIsListed()
    {
        Nav.NavigateTo("/me/messages/c/new");

        var cut = RenderPage<MessagesPage>(actingForASpace: true);

        cut.WaitForAssertion(() => Assert.Contains("Only people you can write to", cut.Find(".nc-footer").TextContent));
        Assert.Empty(cut.FindAll("[data-testid=new-chat-row]"));
    }

    // Owner 03.11: one person, one name — the picker shows what the chat head shows; with no name at all the e-mail is the LAST fallback, as a second line and never as the name; the photo is the same one.
    [Fact]
    public void ARowWithAName_ShowsTheNameOverTheRelation_AndARowWithNoName_ShowsTheRelationOverTheEmail()
    {
        var named = Candidate("Danylo Mykhalchenko", FlowOS.BuildingBlocks.Application.Platform.SpaceWriteCandidateKind.Student) with { Email = "d.mykhalchenko@example.com", AvatarRef = "photos/danylo.jpg" };
        var nameless = Candidate("x", FlowOS.BuildingBlocks.Application.Platform.SpaceWriteCandidateKind.Student) with { Name = null, Email = "stand.payer@example.com" };
        _conversations.Candidates = [named, nameless];
        Nav.NavigateTo("/me/messages/c/new");

        var cut = RenderPage<MessagesPage>(actingForASpace: true);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=new-chat-row]").Count));
        var rows = cut.FindAll("[data-testid=new-chat-row]");
        var first = rows.Single(r => r.TextContent.Contains("Danylo"));
        var second = rows.Single(r => !r.TextContent.Contains("Danylo"));
        Assert.Equal("Danylo Mykhalchenko", first.QuerySelector(".nc-name")!.TextContent);
        Assert.Equal("studies with you", first.QuerySelector(".nc-relation")!.TextContent);
        Assert.DoesNotContain("d.mykhalchenko@example.com", first.TextContent);
        Assert.Equal("/media/photos/danylo.jpg", first.QuerySelector("img.nc-photo")!.GetAttribute("src"));
        Assert.Equal("studies with you", second.QuerySelector(".nc-name")!.TextContent);
        Assert.Equal("stand.payer@example.com", second.QuerySelector(".nc-relation")!.TextContent);
        Assert.Equal("S", second.QuerySelector(".nc-avatar")!.TextContent.Trim());
        Assert.Null(second.QuerySelector("img.nc-photo"));
    }

    [Fact]
    public void ANewChatWithAPerson_IsNotThePicker()
    {
        var person = Guid.NewGuid();
        Nav.NavigateTo($"/me/messages/c/new?with={person}&as={Space}");

        var cut = RenderPage<MessagesPage>(actingForASpace: true);

        Assert.Empty(cut.FindAll("[data-testid=new-chat-picker]"));
        Assert.DoesNotContain("ms-shell--pick", cut.Find(".ms-shell").ClassName);
    }

    private sealed class CountingClient : IConversationsClient
    {
        public IReadOnlyList<NewChatCandidate> Candidates { get; set; } = [];

        public Task<ConversationsResult<IReadOnlyList<ChatSearchHit>>> SearchAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, Guid conversationId, string? text, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<IReadOnlyList<ChatSearchHit>>.Success([]));


        public Task<ConversationsResult<IReadOnlyList<NewChatCandidate>>> ListNewChatCandidatesAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<IReadOnlyList<NewChatCandidate>>.Success(Candidates));

        public ConversationsResult<NewConversationView> PrepareWithSpace { get; set; } = ConversationsResult<NewConversationView>.NotFound();

        public TeacherCard? OwnCard { get; set; }

        public Task<ConversationsResult<NewConversationView>> PrepareNewWithSpaceAsync(Guid actorId, Guid counterpartSpaceId, CancellationToken cancellationToken) =>
            Task.FromResult(PrepareWithSpace);

        public Task<TeacherCard?> GetOwnTeacherCardAsync(Guid actorId, CancellationToken cancellationToken) => Task.FromResult(OwnCard);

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

        public IReadOnlyList<ConversationRow> Rows { get; set; } = [];

        public Task<ConversationsResult<IReadOnlyList<ConversationRow>>> ListAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<IReadOnlyList<ConversationRow>>.Success(Rows));

        public Task<ConversationsResult<int>> UnreadAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<int>.Success(Rows.Count(r => r.UnreadCount > 0)));

        public Task<ConversationsResult<ConversationThread>> OpenAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, Guid conversationId, string? olderThanToken, CancellationToken cancellationToken) =>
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

    private sealed class OneUnreadNotification : IPersonalNotificationsClient
    {
        public Task<NotificationsAdminResult<IReadOnlyList<NotificationDto>>> GetMyNotificationsAsync(Guid actorId, CancellationToken cancellationToken) =>
            Task.FromResult(NotificationsAdminResult<IReadOnlyList<NotificationDto>>.Success(
            [
                new NotificationDto(Guid.NewGuid(), NotificationChannel.Email.ToString(), "booking.confirmed", $"actor:{actorId}", "booking:1", "Requested", Moment, IsRead: false)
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
