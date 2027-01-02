using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Web.Components.Pages.Notifications;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Conversations;
using FlowOS.Web.LiveSignals;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace FlowOS.Tests.Component;

// #7459 (A6) — the conversation: the header, the stream, who wrote for a space, the input that replaces the dock, the refusals in the
// server's own words, the plate with a retry when a send fails, read-only, not-found, the read mark, and a live re-read.
public sealed class InboxConversationTests : FlowOSTestContext
{
    private static readonly Guid Actor = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Studio = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid Conversation = Guid.Parse("44444444-4444-4444-4444-444444444444");

    private readonly FakeClient _client = new();
    private readonly FakeTemplates _templates = new();
    private readonly LiveSignalBroker _broker = new(NullLogger<LiveSignalBroker>.Instance);
    private readonly ClaimsPrincipal _user;

    public InboxConversationTests()
    {
        _user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("platform_actor_id", Actor.ToString()), new Claim("tenant_id", Studio.ToString())], "test"));
        Services.AddSingleton<IConversationsClient>(_client);
        Services.AddSingleton<IUserTemplatesClient>(_templates);
        Services.AddSingleton<ILiveSignals>(_broker);
        // #7505 — the draft store the conversation restores its text from; with no draft in the tab (loose JS) it answers nothing and the tests below see no draft.
        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;
        Services.AddScoped<FlowOS.Web.Drafts.IDraftStore, FlowOS.Web.Drafts.DraftStore>();
        Services.AddSingleton(new CircuitLiveSignals(_broker, new FixedUser(_user), NullLogger<CircuitLiveSignals>.Instance));
        // The search scrolls the stream to a hit through a small module (chat-search.js); the scroll is the browser's, so here a call to it simply returns nothing.
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private static ConversationRow Header(Guid? forSpace = null, string? spaceName = null, bool readOnly = false,
        ConversationRelation relation = ConversationRelation.None, Guid? id = null, string name = "Ірина Мороз") =>
        new(id ?? Conversation, ConversationCounterpartKind.Person, Guid.NewGuid(), name, relation, forSpace, spaceName,
            DateTimeOffset.UtcNow, 0, readOnly, null);

    private static ConversationMessage Msg(string text, bool mine = false, bool fromMySide = false, Guid? forSpace = null, string? spaceName = null,
        string? author = "Анна Мельник", bool redacted = false, DateTimeOffset? at = null, MessageCard? card = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), author, mine, fromMySide || mine, forSpace, spaceName, text, redacted, at ?? DateTimeOffset.UtcNow, card);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPane(Action<ComponentParameterCollectionBuilder<InboxConversation>>? more = null, Guid? conversation = null) =>
        Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(x => x.Value, Task.FromResult(new AuthenticationState(_user)))
            .AddChildContent<InboxConversation>(b =>
            {
                b.Add(x => x.ConversationId, conversation ?? Conversation);
                more?.Invoke(b);
            }));

    private void Thread(ConversationRow header, params ConversationMessage[] messages) =>
        _client.Thread = new ConversationThread(header, messages, false, null);

    // #13943 — the initials stand under the picture here, and a transparent logo let them through.
    [Theory]
    [InlineData(ConversationCounterpartKind.Space, true)]
    [InlineData(ConversationCounterpartKind.Person, false)]
    public void TheLogoOfASpace_HasTheGroundOfALogo_AndAFaceDoesNot(ConversationCounterpartKind kind, bool logo)
    {
        Thread(Header() with { CounterpartKind = kind, CounterpartAvatarRef = "a.webp" });

        var cut = RenderPane();

        cut.WaitForAssertion(() => Assert.Equal(logo, Assert.Single(cut.FindAll(".ic-head .ic-photo")).ClassList.Contains("space-logo")));
    }

    // #13950 — the head of a conversation that has no message yet drew the initials though the page it was opened from drew the picture.
    [Theory]
    [InlineData(true, "a.webp")]
    [InlineData(false, "a.webp")]
    [InlineData(true, null)]
    [InlineData(false, null)]
    public void ANewConversation_DrawsThePictureOfItsCounterpart_AndTheInitialsWithoutOne(bool space, string? picture)
    {
        _client.PrepareResult = ConversationsResult<NewConversationView>.Success(new NewConversationView(null, "Марія Бондар", null, picture));

        var cut = RenderPane(b => _ = space ? b.Add(x => x.NewWithSpace, Studio) : b.Add(x => x.NewWith, Guid.NewGuid()), Guid.Empty);

        cut.WaitForAssertion(() => Assert.Contains("МБ", cut.Find(".ic-head .ic-avatar").TextContent));
        var drawn = cut.FindAll(".ic-head .ic-photo");
        if (picture is null)
        {
            Assert.Empty(drawn);
            return;
        }

        Assert.Equal("/media/a.webp", Assert.Single(drawn).GetAttribute("src"));
        Assert.Equal(space, drawn[0].ClassList.Contains("space-logo"));
    }

    [Fact]
    public void MyMessage_HasOneTick_UntilTheOtherSideHasReadUpToIt_ThenTwo_AndTheirOwnHasNone()
    {
        var at = new DateTimeOffset(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);
        Thread(Header(), Msg("їх", at: at.AddMinutes(-5)), Msg("моє", mine: true, at: at));
        var cut = RenderPane();
        cut.WaitForAssertion(() =>
        {
            var bubbles = cut.FindAll(".ic-msg");
            Assert.Empty(bubbles[0].QuerySelectorAll(".ic-ticks"));
            Assert.Equal("Sent", bubbles[1].QuerySelector(".ic-ticks")!.GetAttribute("aria-label"));
            Assert.Empty(cut.FindAll(".ic-ticks--read"));
        });

        _client.Thread = _client.Thread! with { CounterpartReadUpTo = at };
        var read = RenderPane();

        read.WaitForAssertion(() => Assert.Equal("Read", read.Find(".ic-msg--mine .ic-ticks--read").GetAttribute("aria-label")));
    }

    [Fact]
    public void ItShowsWhoTheConversationIsWith_AndInWhatRelation()
    {
        Thread(Header(Studio, "Flow Studio", relation: ConversationRelation.StudentOfThisSpace), Msg("Привіт"));

        var cut = RenderPane();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Ірина Мороз", cut.Find(".ic-name").TextContent);
            Assert.Equal("studies with you · Flow Studio", cut.Find(".ic-relation").TextContent);
        });
    }

    [Fact]
    public void TheStreamIsOldestFirst_WithADaySeparator_AndMyBubblesMarked()
    {
        Thread(Header(), Msg("перше"), Msg("моє", mine: true));

        var cut = RenderPane();

        cut.WaitForAssertion(() =>
        {
            var bubbles = cut.FindAll(".ic-bubble");
            Assert.Equal(["перше", "моє"], bubbles.Select(b => b.TextContent));
            Assert.Single(cut.FindAll(".ic-msg--mine"));
            Assert.Equal("Today", cut.Find(".ic-day").TextContent);
            // The scroller is reversed so it opens on the newest message; the inner wrapper is what keeps the reading order, so the bubbles live in it.
            Assert.Equal(2, cut.FindAll(".ic-stream > .ic-stream-inner .ic-bubble").Count);
        });
    }

    // Boards ChatTeacher / DeskChatTeacher (#9733): the time rides the last line of the text and says only the time; a message written for a space keeps its caption on a line of its own.
    [Fact]
    public void APlainMessage_CarriesOnlyTheTimeInline_AndASpaceMessageKeepsItsCaptionApart()
    {
        var at = new DateTimeOffset(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);
        Thread(Header(), Msg("їх", at: at), Msg("від простору", forSpace: Studio, spaceName: "Flow Studio", at: at.AddMinutes(1)));

        var cut = RenderPane();

        cut.WaitForAssertion(() =>
        {
            var by = cut.FindAll(".ic-by");
            Assert.Equal(2, by.Count);
            Assert.Contains("ic-by--inline", by[0].ClassList);
            Assert.DoesNotContain("Анна", by[0].TextContent);
            Assert.DoesNotContain("ic-by--inline", by[1].ClassList);
        });
    }

    // Boards ChatTeacher / DeskChatTeacher (#9733): the header's avatar wears the fill the row has in the list.
    [Fact]
    public void ThePersonsAvatarInTheHeader_WearsTheToneOfTheConversation()
    {
        Thread(Header(), Msg("їх"));

        var cut = RenderPane();

        cut.WaitForAssertion(() => Assert.Contains($"ic-avatar--tone-{ConversationAvatarTone.Of(Conversation)}", cut.Find(".ic-avatar").ClassList));
    }

    // D52-H1 (#9746; boards ChatSearch / ChatSearchDark): the magnifier turns the head into the field, a typed text is asked of the server and its hits are lit and counted, and «Готово» gives the head and the input row back.
    [Fact]
    public void TheMagnifier_OpensTheSearch_TheAnswerLightsAndCountsTheHits_AndDoneGivesTheHeadAndTheInputBack()
    {
        var hit = Msg("Світлий зал завтра", at: new DateTimeOffset(2026, 11, 7, 10, 0, 0, TimeSpan.Zero));
        var other = Msg("Дякую", at: new DateTimeOffset(2026, 11, 7, 11, 0, 0, TimeSpan.Zero));
        Thread(Header(), hit, other);
        _client.SearchHits = [new ChatSearchHit(hit.Id, hit.SentAt)];
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=chat-search-open]")));

        cut.Find("[data-testid=chat-search-open]").Click();

        Assert.Empty(cut.FindAll(".ic-name"));
        Assert.Empty(cut.FindAll("button.ic-send"));
        cut.Find("[data-testid=chat-search-field]").Input("зал");

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(["зал"], _client.Searched);
            Assert.Equal("зал", Assert.Single(cut.FindAll("mark")).TextContent);
            Assert.Contains("cs-mark--current", cut.Find("mark").ClassList);
            Assert.Equal("1 of 1", cut.Find("[data-testid=chat-search-count]").TextContent);
            Assert.Empty(cut.FindAll("button.ic-send"));
        });

        cut.Find("[data-testid=chat-search-done]").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("[data-testid=chat-search-field]"));
            Assert.Empty(cut.FindAll("mark"));
            Assert.NotEmpty(cut.FindAll(".ic-name"));
            Assert.NotEmpty(cut.FindAll("button.ic-send"));
        });
    }

    [Fact]
    public void ASearchWithNoHit_SaysNothingWasFound_OnlyAfterTheAnswer_AndALaterKeystrokeAsksAgain()
    {
        Thread(Header(), Msg("Привіт"));
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=chat-search-open]")));
        cut.Find("[data-testid=chat-search-open]").Click();

        cut.Find("[data-testid=chat-search-field]").Input("зал");

        cut.WaitForAssertion(() => Assert.Equal("Nothing found", cut.Find("[data-testid=chat-search-none]").TextContent));
        Assert.Empty(cut.FindAll("mark"));

        cut.Find("[data-testid=chat-search-field]").Input("залу");

        cut.WaitForAssertion(() => Assert.Equal(["зал", "залу"], _client.Searched));
    }

    [Fact]
    public void ABlankSearch_AsksNothing_AndEveryMessageCarriesItsDomIdForTheJump()
    {
        var msg = Msg("Привіт");
        Thread(Header(), msg);
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=chat-search-open]")));
        cut.Find("[data-testid=chat-search-open]").Click();

        cut.Find("[data-testid=chat-search-field]").Input("   ");

        Assert.Empty(_client.Searched);
        Assert.NotNull(cut.Find($"#ic-m-{msg.Id:N}"));
    }

    [Fact]
    public void AMessageWrittenForASpace_AlwaysNamesTheAuthor_OnBothSides()
    {
        Thread(Header(), Msg("від простору", forSpace: Studio, spaceName: "Flow Studio", author: "Анна Мельник"));

        var cut = RenderPane();

        cut.WaitForAssertion(() => Assert.Contains("Анна М. for Flow Studio", cut.Find(".ic-by").TextContent));
    }

    [Fact]
    public void MyOwnMessageWrittenForASpace_SaysYouForTheSpace()
    {
        Thread(Header(Studio, "Flow Studio"), Msg("моє від простору", mine: true, forSpace: Studio, spaceName: "Flow Studio"));

        var cut = RenderPane();

        cut.WaitForAssertion(() => Assert.Contains("You for Flow Studio", cut.Find(".ic-by").TextContent));
    }

    [Fact]
    public void ARedactedMessage_SaysItWasDeleted()
    {
        Thread(Header(), Msg(string.Empty, redacted: true));

        var cut = RenderPane();

        cut.WaitForAssertion(() => Assert.Equal("Message deleted", cut.Find(".ic-bubble").TextContent));
    }

    [Fact]
    public void TheInputSaysWhoTheMessageGoesAs()
    {
        Thread(Header(Studio, "Flow Studio"), Msg("a"));

        var cut = RenderPane();

        cut.WaitForAssertion(() => Assert.Equal("As the space", cut.Find("textarea").GetAttribute("placeholder")));
    }

    // #7450 slice 3 — «Написати» from a card: a conversation that does not exist yet.
    private static readonly Guid Person = Guid.Parse("55555555-5555-5555-5555-555555555555");

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderNew(Guid? asSpace = null) =>
        RenderPane(b => { b.Add(x => x.NewWith, Person); b.Add(x => x.NewAs, asSpace); }, Guid.Empty);

    [Fact]
    public void ANewConversation_OpensEmpty_WithTheCounterpartAndTheSpaceInTheHeader_AndTheFieldFocused()
    {
        _client.PrepareResult = ConversationsResult<NewConversationView>.Success(new NewConversationView(null, "Дарія Коваль", "Flow Studio"));

        var cut = RenderNew(Studio);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Дарія Коваль", cut.Find(".ic-name").TextContent);
            Assert.Contains("Flow Studio", cut.Find(".ic-relation").TextContent);
            Assert.Empty(cut.FindAll(".ic-msg"));
        });
        Assert.Equal((Studio, Person), _client.LastPrepared);
        // Asked for after the render, because `autofocus` does not fire when the pane is mounted by a client-side navigation.
        var focused = JSInterop.VerifyFocusAsyncInvoke();
        Assert.Equal(cut.Find("textarea.ic-field").GetAttribute("blazor:elementreference"), ((ElementReference)focused.Arguments[0]!).Id);
        // Without preventScroll a phone scrolls the pane's ancestor and the header goes off the top.
        Assert.Equal(true, focused.Arguments[1]);
    }

    [Fact]
    public void ANewConversationWithASpace_OpensEmpty_WithTheSpacesNameInTheHeader_AndPreparesForThatSpace()
    {
        _client.PrepareResult = ConversationsResult<NewConversationView>.Success(new NewConversationView(null, "Простір Дихання", null));

        var cut = RenderPane(b => b.Add(x => x.NewWithSpace, Studio), Guid.Empty);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Простір Дихання", cut.Find(".ic-name").TextContent);
            Assert.Empty(cut.FindAll(".ic-msg"));
        });
        Assert.Equal(Studio, _client.LastPreparedSpace);
        Assert.Null(_client.LastPrepared);
    }

    // #12156 layer 5b (board ChatSeekResponse): a teacher who answered a space's request opens the conversation with their profile on the composer and the first line prepared; nothing is sent until they send it.
    [Fact]
    public void ANewConversationAfterAnsweringARequest_OffersTheOwnProfileAsACard_AndTheFirstLine_AndSendsTheCardWithIt()
    {
        _client.PrepareResult = ConversationsResult<NewConversationView>.Success(new NewConversationView(null, "Простір Дихання", null));
        _client.OwnCard = new TeacherCard("Олена Коваль", "olena", ["Звукотерапія"], "Київ");
        _client.StartResult = ConversationsResult<Guid>.Success(Guid.NewGuid());

        var cut = RenderPane(b => b.Add(x => x.NewWithSpace, Studio).Add(x => x.NewCard, "teacher").Add(x => x.NewDiscipline, "Звукотерапія"), Guid.Empty);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=seek-response-card]")));
        Assert.Contains("Олена Коваль", cut.Find("[data-testid=seek-response-card]").TextContent);
        Assert.Contains("звукотерапія", cut.Find("textarea.ic-field").GetAttribute("value") ?? cut.Find("textarea.ic-field").TextContent);
        Assert.Null(_client.LastSpaceStart);

        cut.Find("form.ic-input").Submit();

        cut.WaitForAssertion(() => Assert.NotNull(_client.LastSpaceStart));
        Assert.Equal(new ConversationContextRef("teacher", Actor), _client.LastSpaceContext);
    }

    [Fact]
    public void ARemovedProfileCard_IsNotSent_AndWithoutAnOwnProfileNothingIsOffered()
    {
        _client.PrepareResult = ConversationsResult<NewConversationView>.Success(new NewConversationView(null, "Простір Дихання", null));
        _client.StartResult = ConversationsResult<Guid>.Success(Guid.NewGuid());
        _client.OwnCard = new TeacherCard("Олена Коваль", "olena", ["Звукотерапія"], "Київ");

        var cut = RenderPane(b => b.Add(x => x.NewWithSpace, Studio).Add(x => x.NewCard, "teacher").Add(x => x.NewDiscipline, "Звукотерапія"), Guid.Empty);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=seek-response-card]")));
        cut.Find("[data-testid=seek-response-card-remove]").Click();
        Assert.Empty(cut.FindAll("[data-testid=seek-response-card]"));
        cut.Find("form.ic-input").Submit();

        cut.WaitForAssertion(() => Assert.NotNull(_client.LastSpaceStart));
        Assert.Null(_client.LastSpaceContext);
    }

    [Fact]
    public void ATeacherCardInTheStream_ShowsTheNameAndLink_AndTheUnavailableLabelWhenThereIsNothingToShow()
    {
        Thread(
            Header(),
            Msg("Відгукуюсь", card: new MessageCard("teacher", null, new TeacherCard("Олена Коваль", "olena", ["Звукотерапія"], "Київ"))),
            Msg("Ще раз", card: new MessageCard("teacher", null, null)));

        var cut = RenderPane();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ic-teacher").Count));
        Assert.Equal("/p/olena", cut.Find("a[data-testid=conversation-teacher-card]").GetAttribute("href"));
        Assert.Equal("Profile unavailable", cut.Find(".ic-teacher--gone").TextContent.Trim());
    }

    [Fact]
    public void ANewConversationWithASpace_WhenTheClientAnswersNotFound_ShowsNotFound_AndStartsNothing()
    {
        var cut = RenderPane(b => b.Add(x => x.NewWithSpace, Studio), Guid.Empty);

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("textarea.ic-field")));
        Assert.Null(_client.LastSpaceStart);
    }

    // DEC-425 (D52-X28; boards ChatSupport / ChatSupportSpace): the thread with the platform — the platform's name and mark in the head, when it answers (a person's thread) or who of the
    // space sees it (a space's), and the operator's line opening with their first name only.
    private static ConversationRow SupportHeader(Guid? forSpace = null, string? spaceName = null) =>
        new(Conversation, ConversationCounterpartKind.Platform, Guid.NewGuid(), null, ConversationRelation.None, forSpace, spaceName, new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero), 0, false, null);

    private static ConversationMessage FromPlatform(string text, string? operatorFirstName = "Данило") =>
        new(Guid.NewGuid(), Guid.Parse("f10a05ff-0000-4000-8000-000000000001"), operatorFirstName, false, false, null, null, text, false, new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero), null);

    [Fact]
    public void APersonsSupportThread_HasThePlatformsNameAndMark_AndSaysWhenItAnswers()
    {
        Thread(SupportHeader(), FromPlatform("Дякуємо, бачимо платіж"));

        var cut = RenderPane();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("FlowOS Support", cut.Find(".ic-name").TextContent);
            Assert.Equal("we reply on working days, 10:00–19:00", cut.Find(".ic-relation").TextContent);
            Assert.Equal("f", cut.Find(".ic-avatar").TextContent.Trim());
            Assert.Contains("ic-avatar--platform", cut.Find(".ic-avatar").ClassName, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void ASpacesSupportThread_SaysWhoOfTheSpaceSeesIt()
    {
        Thread(SupportHeader(Studio, "Простір Дихання"), FromPlatform("Оплата пройшла"));

        var cut = RenderPane();

        cut.WaitForAssertion(() => Assert.Equal("Простір Дихання · seen by the owner and administrators", cut.Find(".ic-relation").TextContent));
    }

    [Fact]
    public void TheOperatorsLine_OpensWithTheirFirstName_AndAMessageOfTheirOwnDoesNot()
    {
        Thread(SupportHeader(), FromPlatform("Дякуємо, бачимо платіж"), Msg("А якщо не зʼявиться?", mine: true));

        var cut = RenderPane();

        cut.WaitForAssertion(() =>
        {
            var bubbles = cut.FindAll(".ic-bubble").Select(b => b.TextContent.Trim()).ToList();
            Assert.Equal("Данило · Дякуємо, бачимо платіж", bubbles[0]);
            Assert.Equal("А якщо не зʼявиться?", bubbles[1]);
        });
    }

    // Boards ChatSupportWelcome / DeskChatSupportWelcome (D52-X60): the founder's welcome signs itself, so it carries no «Данило · » prefix, and its bubble is the wider
    // welcome one; an operator's answer in the same thread keeps both as they were.
    private static ConversationMessage Welcome(string text, MessageKind kind = MessageKind.WelcomeStudent) =>
        FromPlatform(text) with { Kind = kind };

    [Theory]
    [InlineData(MessageKind.WelcomeStudent)]
    [InlineData(MessageKind.WelcomeTeaching)]
    public void TheFoundersWelcome_HasNoPrefix_AndTheWelcomeBubble_WhileAnOperatorsAnswerKeepsItsPrefix(MessageKind kind)
    {
        Thread(SupportHeader(), Welcome("Вітаємо у FlowOS!\n\nТут можна знайти заняття.", kind), FromPlatform("Дякуємо, бачимо платіж"));

        var cut = RenderPane();

        cut.WaitForAssertion(() =>
        {
            var bubbles = cut.FindAll(".ic-bubble").Select(b => b.TextContent.Trim()).ToList();
            Assert.Equal("Вітаємо у FlowOS!\n\nТут можна знайти заняття.", bubbles[0]);
            Assert.Equal("Данило · Дякуємо, бачимо платіж", bubbles[1]);
            var shapes = cut.FindAll(".ic-msg");
            Assert.Contains("ic-msg--welcome", shapes[0].ClassList);
            Assert.DoesNotContain("ic-msg--welcome", shapes[1].ClassList);
        });
    }

    [Fact]
    public void AnOperatorWithNoFirstName_LeavesTheLineWithoutAPrefix()
    {
        Thread(SupportHeader(), FromPlatform("Дякуємо", operatorFirstName: null));

        var cut = RenderPane();

        cut.WaitForAssertion(() => Assert.Equal("Дякуємо", cut.Find(".ic-bubble").TextContent.Trim()));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderNewSupport(Guid? asSpace = null) =>
        RenderPane(b => { b.Add(x => x.NewSupport, true); b.Add(x => x.NewAs, asSpace); }, Guid.Empty);

    [Fact]
    public void ANewSupportThread_OpensEmpty_WithThePlatformInTheHead_AndSaysWhatTheFirstMessageDoes()
    {
        _client.SupportPrepared = ConversationsResult<NewConversationView>.Success(new NewConversationView(null, null, null));

        var cut = RenderNewSupport();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("FlowOS Support", cut.Find(".ic-name").TextContent);
            Assert.Equal("Write what happened — FlowOS Support will answer here.", cut.Find("[data-testid=chat-empty] .ic-empty-text").TextContent);
            Assert.Empty(cut.FindAll(".ic-msg"));
        });
        Assert.Null(_client.LastSupportPreparedFor);
    }

    [Fact]
    public void ANewSpacesSupportThread_IsPreparedForThatSpace_AndTheHeadNamesIt()
    {
        _client.SupportPrepared = ConversationsResult<NewConversationView>.Success(new NewConversationView(null, null, "Простір Дихання"));

        var cut = RenderNewSupport(Studio);

        cut.WaitForAssertion(() => Assert.Equal("Простір Дихання · seen by the owner and administrators", cut.Find(".ic-relation").TextContent));
        Assert.Equal(Studio, _client.LastSupportPreparedFor);
    }

    [Fact]
    public void TheFirstMessage_GoesToSupport_AsThePerson_AndTheAddressBecomesTheThreads()
    {
        _client.SupportPrepared = ConversationsResult<NewConversationView>.Success(new NewConversationView(null, null, null));
        var thread = Guid.NewGuid();
        _client.StartResult = ConversationsResult<Guid>.Success(thread);
        var cut = RenderNewSupport();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("textarea.ic-field")));

        cut.Find("textarea.ic-field").Input("Оплатила, а запису немає");
        cut.Find("form.ic-input").Submit();

        cut.WaitForAssertion(() => Assert.Equal((null, "Оплатила, а запису немає"), _client.LastSupportSend));
        Assert.EndsWith($"/me/messages/c/{thread}", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public void ASupportThreadThatAlreadyExists_IsOpenedInsteadOfASecondOne()
    {
        var existing = Guid.NewGuid();
        _client.SupportPrepared = ConversationsResult<NewConversationView>.Success(new NewConversationView(existing, null, null));

        RenderNewSupport();

        Assert.EndsWith($"/me/messages/c/{existing}", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    // Board ChatNewEmpty (owner 03.11): an empty thread says what the first message does and who will see it — by the FIRST name of a person, the name of a space.
    [Fact]
    public void AnEmptyNewChat_SaysWhoWillSeeTheFirstMessage_ByTheFirstName()
    {
        _client.PrepareResult = ConversationsResult<NewConversationView>.Success(new NewConversationView(null, "Дарія Коваль", null));

        var cut = RenderNew();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("No conversation yet", cut.Find("[data-testid=chat-empty] .ic-empty-title").TextContent);
            Assert.Equal("Write the first message — Дарія will see it in their «Messages».", cut.Find("[data-testid=chat-empty] .ic-empty-text").TextContent);
            Assert.Contains("ic-stream--empty", cut.Find(".ic-stream").ClassName);
        });
    }

    [Fact]
    public void AnEmptyChatWithASpace_NamesTheSpaceWhole_AndAThreadWithMessagesHasNoPlate()
    {
        _client.PrepareResult = ConversationsResult<NewConversationView>.Success(new NewConversationView(null, "Простір Дихання", null));
        var cut = RenderPane(b => b.Add(x => x.NewWithSpace, Studio), Guid.Empty);

        cut.WaitForAssertion(() => Assert.Contains("Простір Дихання will see it", cut.Find("[data-testid=chat-empty] .ic-empty-text").TextContent));

        Thread(Header(Studio, "Flow Studio"), Msg("a"));
        var withMessage = RenderPane();

        withMessage.WaitForAssertion(() => Assert.NotEmpty(withMessage.FindAll(".ic-msg")));
        Assert.Empty(withMessage.FindAll("[data-testid=chat-empty]"));
    }

    [Fact]
    public void ANewConversation_OfAPairThatAlreadyHasAThread_OpensThatThread_NeverASecond()
    {
        var existing = Guid.NewGuid();
        _client.PrepareResult = ConversationsResult<NewConversationView>.Success(new NewConversationView(existing, null, null));

        RenderNew(Studio);

        Assert.EndsWith($"/me/messages/c/{existing}", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public void ANewConversation_ThatTheReaderMayNotStart_IsNotFound_LikeAMissingOne()
    {
        _client.PrepareResult = ConversationsResult<NewConversationView>.NotFound();

        var cut = RenderNew(Studio);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ic-back-link")));
        Assert.Empty(cut.FindAll("textarea.ic-field"));
    }

    [Fact]
    public void TheFirstSend_CreatesTheThread_AndTheUrlBecomesTheThreadsOwn()
    {
        var created = Guid.NewGuid();
        _client.PrepareResult = ConversationsResult<NewConversationView>.Success(new NewConversationView(null, "Дарія Коваль", "Flow Studio"));
        _client.StartResult = ConversationsResult<Guid>.Success(created);
        var cut = RenderNew(Studio);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("textarea.ic-field")));

        cut.Find("textarea.ic-field").Input("Привіт!");
        cut.Find("form.ic-input").Submit();

        cut.WaitForAssertion(() => Assert.EndsWith($"/me/messages/c/{created}", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal));
        Assert.Equal((Studio, Person, "Привіт!"), _client.LastStart);
    }

    [Fact]
    public void ARefusedFirstSend_ShowsTheServersWords_KeepsTheText_AndCreatesNothing()
    {
        _client.PrepareResult = ConversationsResult<NewConversationView>.Success(new NewConversationView(null, "Дарія Коваль", null));
        _client.StartResult = ConversationsResult<Guid>.Refused("conversations.no_basis");
        var cut = RenderNew();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("textarea.ic-field")));

        cut.Find("textarea.ic-field").Input("Привіт!");
        cut.Find("form.ic-input").Submit();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.Find(".ic-refusal").TextContent));
        Assert.Equal("Привіт!", cut.Find("textarea.ic-field").GetAttribute("value"));
        Assert.DoesNotContain("/c/", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    // D24-C3: choosing a template pours it into the field as a DRAFT with the context filled in; nothing is sent, the panel closes.
    [Fact]
    public void ChoosingATemplate_FillsTheFieldAsADraft_AndSendsNothing()
    {
        _templates.Rows.Add(new UserTemplateRow(Guid.NewGuid(), "Вітання", "Привіт, {{name}}! Вітає {{space}}. Клас: {{class}}", ["name", "space", "class"]));
        Thread(Header(Studio, "Flow Studio"), Msg("a"));
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.ic-tpl")));

        cut.Find("button.ic-tpl").Click();
        cut.WaitForAssertion(() => Assert.Equal("Вітання", cut.Find(".tp-row-title").TextContent));
        cut.Find(".tp-pick").Click();

        cut.WaitForAssertion(() => Assert.Equal("Привіт, Ірина Мороз! Вітає Flow Studio. Клас: {{class}}", cut.Find("textarea.ic-field").GetAttribute("value")));
        Assert.Empty(cut.FindAll(".tp"));
        Assert.Null(_client.LastSend);
        Assert.Null(cut.Find("button.ic-send").GetAttribute("disabled"));
    }

    // D52-E14 (owner 19.11, board ConvoTpl): an owner with no template of their own is offered «Ласкаво просимо» — what «Привітати» on the old student sheet became.
    // It is a DRAFT with the space filled in, has no pencil (it is not stored), and goes away the moment the owner has one of their own (the control).
    [Fact]
    public void AnOwnerWithNoTemplates_IsOfferedTheWelcomeStarter_AsADraft()
    {
        Thread(Header(Studio, "Flow Studio"), Msg("a"));
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.ic-tpl")));

        cut.Find("button.ic-tpl").Click();
        cut.WaitForAssertion(() => Assert.Equal("Welcome", cut.Find(".tp-starter .tp-row-title").TextContent));
        Assert.Empty(cut.FindAll(".tp-edit"));
        cut.Find(".tp-starter .tp-pick").Click();

        cut.WaitForAssertion(() => Assert.Contains("Flow Studio", cut.Find("textarea.ic-field").GetAttribute("value"), StringComparison.Ordinal));
        Assert.Null(_client.LastSend);
    }

    // A conversation as a PERSON has no space to name: the starter then greets by the recipient's name, and the draft carries no raw {{space}}.
    [Fact]
    public void TheStarter_InAConversationAsAPerson_NamesTheRecipient_NotASpace()
    {
        Thread(Header(), Msg("a"));
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.ic-tpl")));

        cut.Find("button.ic-tpl").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".tp-starter .tp-pick")));
        cut.Find(".tp-starter .tp-pick").Click();

        cut.WaitForAssertion(() => Assert.Contains("Ірина Мороз", cut.Find("textarea.ic-field").GetAttribute("value"), StringComparison.Ordinal));
        Assert.DoesNotContain("{{", cut.Find("textarea.ic-field").GetAttribute("value"), StringComparison.Ordinal);
    }

    // The starter fits a conversation with a person, not every place the panel is used (the team chat, a message to everyone booked on a class): a panel that
    // is not told so shows the plain empty line. The control for the conversation tests above, which do show it.
    [Fact]
    public void ThePanel_WithoutTheStarterSwitch_OffersNoStarter_AndSaysItIsEmpty()
    {
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(x => x.Value, Task.FromResult(new AuthenticationState(_user)))
            .AddChildContent<TemplatesPanel>());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".tp-empty")));
        Assert.Empty(cut.FindAll(".tp-starter"));
    }

    [Fact]
    public void AnOwnerWithATemplate_IsNotOfferedTheStarter()
    {
        _templates.Rows.Add(new UserTemplateRow(Guid.NewGuid(), "Вітання", "Привіт, {{name}}!", ["name"]));
        Thread(Header(Studio, "Flow Studio"), Msg("a"));
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.ic-tpl")));

        cut.Find("button.ic-tpl").Click();
        cut.WaitForAssertion(() => Assert.Equal("Вітання", cut.Find(".tp-row-title").TextContent));
        Assert.Empty(cut.FindAll(".tp-starter"));
    }

    // A conversation as a space shows THAT space's templates; as a person, the person's own.
    [Fact]
    public void TheTemplatesListedAreThoseOfTheSideTheReaderIsOn()
    {
        Thread(Header(Studio, "Flow Studio"), Msg("a"));
        var asSpace = RenderPane();
        asSpace.WaitForAssertion(() => Assert.NotEmpty(asSpace.FindAll("button.ic-tpl")));
        asSpace.Find("button.ic-tpl").Click();
        asSpace.WaitForAssertion(() => Assert.Equal(Studio, _templates.LastListedForSpace));
    }

    [Fact]
    public void ThePersonsOwnConversation_ListsThePersonsOwnTemplates()
    {
        Thread(Header(), Msg("a"));
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.ic-tpl")));
        _templates.Rows.Add(new UserTemplateRow(Guid.NewGuid(), "Моє", "Текст", []));

        cut.Find("button.ic-tpl").Click();

        cut.WaitForAssertion(() => Assert.Equal("Моє", cut.Find(".tp-row-title").TextContent));
        Assert.Null(_templates.LastListedForSpace);
    }

    // D52-X6b (#11183, D52-K20, D52-E2, board ConvoTpl): the panel is a sheet whose only action is ONE round key in its own foot — «Новий шаблон» — with no «Назад» and no text button at the end of the list.
    [Fact]
    public void TheTemplatesSheet_HasOneKeyInItsOwnFoot_AndNoBackButton()
    {
        Thread(Header(), Msg("a"));
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.ic-tpl")));
        cut.Find("button.ic-tpl").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".tp-starter")));

        var key = Assert.Single(cut.FindAll(".tp-foot button.ar-key"));
        Assert.Equal("New template", key.GetAttribute("aria-label"));
        Assert.DoesNotContain("Back", cut.Find(".tp-foot").TextContent);
    }

    [Fact]
    public void ANewTemplate_IsMadeInThePanel_AndAppearsInTheList()
    {
        Thread(Header(), Msg("a"));
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.ic-tpl")));
        cut.Find("button.ic-tpl").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".tp-starter")));

        cut.Find(".tp-foot button.ar-key").Click();
        cut.Find("#tp-title").Input("Нагадування");
        cut.Find("#tp-body").Input("Завтра о {{time}}");
        cut.Find(".tp-foot button.ar-key[aria-label=Save]").Click();

        cut.WaitForAssertion(() => Assert.Equal("Нагадування", cut.Find(".tp-row-title").TextContent));
        Assert.Equal(("Нагадування", "Завтра о {{time}}", (Guid?)null), _templates.Created);
    }

    [Fact]
    public void ARefusedTemplate_ShowsTheServersWords_AndStaysInTheForm()
    {
        _templates.RefuseWith = "conversations.template_title_taken";
        Thread(Header(), Msg("a"));
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.ic-tpl")));
        cut.Find("button.ic-tpl").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".tp-foot")));
        cut.Find(".tp-foot button.ar-key").Click();
        cut.Find("#tp-title").Input("Моє");
        cut.Find("#tp-body").Input("Текст");

        cut.Find(".tp-foot button.ar-key[aria-label=Save]").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.Find(".tp-error").TextContent));
        Assert.NotEmpty(cut.FindAll("#tp-title"));
    }

    [Fact]
    public void SendIsOffWhileTheFieldIsEmpty_AndOnceThereIsText()
    {
        Thread(Header(), Msg("a"));
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("button.ic-send").GetAttribute("disabled")));

        cut.Find("textarea").Input("Привіт");

        Assert.Null(cut.Find("button.ic-send").GetAttribute("disabled"));
    }

    [Fact]
    public void Sending_GoesAsTheSideTheReaderIsOn_ClearsTheField_AndReadsAgain()
    {
        Thread(Header(Studio, "Flow Studio"), Msg("a"));
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ic-bubble")));
        cut.Find("textarea").Input("Чекаємо на вас");

        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal((Actor, (Guid?)Studio, "Чекаємо на вас"), (_client.LastSend!.Value.Actor, _client.LastSend.Value.Space, _client.LastSend.Value.Text));
            Assert.Equal(string.Empty, cut.Find("textarea").GetAttribute("value") ?? string.Empty);
            Assert.True(_client.Opens >= 2);
        });
    }

    [Fact]
    public void ControlEnterSends_AndPlainEnterDoesNot()
    {
        Thread(Header(), Msg("a"));
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ic-bubble")));
        cut.Find("textarea").Input("Привіт");

        cut.Find("textarea").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        Assert.Null(_client.LastSend);

        cut.Find("textarea").KeyDown(new KeyboardEventArgs { Key = "Enter", CtrlKey = true });
        cut.WaitForAssertion(() => Assert.NotNull(_client.LastSend));
    }

    [Fact]
    public void ARefusal_IsShownInTheServersWords_AndTheTextStaysInTheField()
    {
        Thread(Header(), Msg("a"));
        _client.SendResult = ConversationsResult<Guid>.Refused("conversations.no_basis");
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ic-bubble")));
        cut.Find("textarea").Input("Привіт");

        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("no longer connected", cut.Find(".ic-refusal").TextContent);
            Assert.DoesNotContain("conversations.no_basis", cut.Markup);
            Assert.Equal("Привіт", cut.Find("textarea").GetAttribute("value"));
        });
    }

    // #14135, boards ChatMore … ChatReported. With the loose script `wide()` answers false, so these are the phone's sheets; the menus of a wide screen are set up by WideScreen().
    private static readonly Guid SupportThread = Guid.Parse("55555555-5555-5555-5555-555555555555");

    private void WideScreen()
    {
        var module = JSInterop.SetupModule($"./js/chat-menu.js?v={FlowOS.Web.AssetVersion.OfScript("chat-menu")}");
        module.Mode = JSRuntimeMode.Loose;
        module.Setup<bool>("wide").SetResult(true);
    }

    private static void Press(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string scope, string text) =>
        cut.FindAll($"{scope} button").Single(b => b.TextContent.Trim() == text).Click();

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> OpenMore(Action<ComponentParameterCollectionBuilder<InboxConversation>>? more = null)
    {
        var cut = RenderPane(more);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".csf-key")));
        cut.Find(".csf-key").Click();
        return cut;
    }

    [Fact]
    public void TheMoreKey_OpensReportAndBlock_AndTheBlockIsAskedFirst_ThenClosesTheComposer()
    {
        Thread(Header(), Msg("привіт"));
        var refreshed = 0;
        var cut = OpenMore(b => b.Add(x => x.OnRead, () => refreshed++));
        cut.WaitForAssertion(() => Assert.Equal("Ірина Мороз", cut.Find("[data-step=More] .csf-title").TextContent));
        refreshed = 0;

        Press(cut, "[data-step=More]", "Block in messages");
        Assert.Contains("Ірина will not be able to write to you", cut.Find("[data-step=Block] .csf-text").TextContent);
        Assert.Empty(_client.Blocks);
        Press(cut, "[data-step=Block]", "Block");

        cut.WaitForAssertion(() =>
        {
            Assert.Equal((null, true), Assert.Single(_client.Blocks));
            Assert.Contains("You blocked this conversation", cut.Find("[data-testid=chat-blocked]").TextContent);
            Assert.True(cut.Find("textarea.ic-field").HasAttribute("disabled"));
            Assert.Empty(cut.FindAll(".csf"));
            Assert.Equal(1, refreshed);
        });
    }

    [Fact]
    public void Unblock_OpensTheComposerAgain_AndABlockedOneIsNotOfferedTheBlockTwice()
    {
        Thread(Header(Studio, "Flow Studio") with { IsBlockedByMe = true }, Msg("привіт"));
        var cut = OpenMore();
        cut.WaitForAssertion(() => Assert.Equal(["Report"], cut.FindAll("[data-step=More] button").Select(b => b.TextContent.Trim())));

        cut.Find(".ic-unblock").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(((Guid?)Studio, false), Assert.Single(_client.Blocks));
            Assert.Empty(cut.FindAll("[data-testid=chat-blocked]"));
            Assert.False(cut.Find("textarea.ic-field").HasAttribute("disabled"));
        });
    }

    [Fact]
    public void ASpace_IsBlockedInItsOwnWords_TheNoticesOfBookingsStay()
    {
        Thread(Header(name: "Flow Studio") with { CounterpartKind = ConversationCounterpartKind.Space }, Msg("привіт"));
        var cut = OpenMore();

        Press(cut, "[data-step=More]", "Block in messages");

        cut.WaitForAssertion(() => Assert.Contains("Notifications about your bookings", cut.Find("[data-step=Block] .csf-text").TextContent));
    }

    [Fact]
    public void ABlockThatWasRefused_SaysSo_AndTheSheetStays()
    {
        Thread(Header(), Msg("привіт"));
        _client.BlockResult = ConversationsResult<bool>.NotFound();
        var cut = OpenMore();
        Press(cut, "[data-step=More]", "Block in messages");

        Press(cut, "[data-step=Block]", "Block");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.Find("[data-step=Block] [data-testid=chat-safety-error]").TextContent));
        Assert.Empty(cut.FindAll("[data-testid=chat-blocked]"));
    }

    [Fact]
    public async Task AMessageOfTheOtherSide_IsReported_WithItsWords_AReason_AndTheDetails_AndTheAnswerComesToSupport()
    {
        var theirs = Msg("Пожалкуєш.");
        Thread(Header(), theirs, Msg("моє", mine: true));
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.Equal([theirs.Id.ToString()], cut.FindAll("[data-message-menu]").Select(m => m.GetAttribute("data-message-menu"))));

        await cut.FindComponent<ChatSafety>().Instance.OpenMessageMenu(theirs.Id.ToString(), false, 0, 0);
        cut.WaitForAssertion(() => Assert.Contains("Пожалкуєш.", cut.Find("[data-step=Message] .csf-quote").TextContent));
        Press(cut, "[data-step=Message]", "Report");
        Assert.Contains("Пожалкуєш.", cut.Find("[data-step=Report] .csf-quote").TextContent);
        Assert.True(cut.Find(".csf-wide--go").HasAttribute("disabled"));
        cut.FindAll(".csf-reason input")[1].Change("Threat");
        cut.Find("[data-step=Report] textarea").Change("Двічі");
        cut.Find(".csf-wide--go").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal((null, theirs.Id, MessageReportReason.Threat, "Двічі"), Assert.Single(_client.Reports));
            Assert.Equal($"/me/messages/c/{SupportThread}", cut.Find("[data-step=Sent] [data-testid=chat-report-thread]").GetAttribute("href"));
        });
    }

    [Fact]
    public async Task OnesOwnOrARedactedMessage_HasNoMenu_ThoughItIsAskedFor()
    {
        var mine = Msg("моє", mine: true);
        var redacted = Msg(string.Empty, redacted: true);
        Thread(Header(), mine, redacted);
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".csf-key")));

        await cut.FindComponent<ChatSafety>().Instance.OpenMessageMenu(mine.Id.ToString(), false, 0, 0);
        await cut.FindComponent<ChatSafety>().Instance.OpenMessageMenu(redacted.Id.ToString(), false, 0, 0);

        Assert.Empty(cut.FindAll(".csf"));
        Assert.Empty(cut.FindAll("[data-message-menu]"));
    }

    [Fact]
    public void AReportOfThePerson_QuotesNothing_AndARefusalKeepsWhatWasChosen()
    {
        Thread(Header(), Msg("привіт"));
        _client.ReportResult = ConversationsResult<Guid>.Refused("conversations.report_details_too_long");
        var cut = OpenMore();
        Press(cut, "[data-step=More]", "Report");
        Assert.Empty(cut.FindAll(".csf-quote"));
        cut.FindAll(".csf-reason input")[2].Change("Spam");

        cut.Find(".csf-wide--go").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("conversations.", cut.Find("[data-step=Report] [data-testid=chat-safety-error]").TextContent);
            Assert.True(cut.FindAll(".csf-reason input")[2].HasAttribute("checked"));
            Assert.Null(Assert.Single(_client.Reports).Message);
        });
    }

    [Fact]
    public async Task AWideScreen_DrawsAMenu_TheHeadsWithBothRows_AMessagesWithTheReportOnly()
    {
        WideScreen();
        var theirs = Msg("привіт");
        Thread(Header(), theirs);
        var cut = OpenMore();
        cut.WaitForAssertion(() => Assert.Equal(["Report", "Block in messages"], cut.FindAll("[role=menu] [role=menuitem]").Select(r => r.TextContent.Trim())));
        Assert.Equal("true", cut.Find(".csf-key").GetAttribute("aria-expanded"));
        Assert.Empty(cut.FindAll(".csf"));

        cut.Find(".csf-key").Click();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[role=menu]")));
        await cut.FindComponent<ChatSafety>().Instance.OpenMessageMenu(theirs.Id.ToString(), true, 10, 20);

        cut.WaitForAssertion(() => Assert.Equal(["Report"], cut.FindAll("[role=menu] [role=menuitem]").Select(r => r.TextContent.Trim())));
        Press(cut, "[role=menu]", "Report");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-step=Report]")));
    }

    [Fact]
    public void Support_IsNeitherReportedNorBlocked()
    {
        Thread(Header() with { CounterpartKind = ConversationCounterpartKind.Platform }, Msg("вітаємо"));
        var cut = RenderPane();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ic-bubble")));
        Assert.Empty(cut.FindAll(".csf-key"));
        Assert.Empty(cut.FindAll("[data-message-menu]"));
    }

    [Fact]
    public void AMessageTheOtherSideDoesNotTake_StaysOnTheScreenAsNotDelivered_WithNoTick_AndNoReason()
    {
        Thread(Header(), Msg("a"));
        _client.SendResult = ConversationsResult<Guid>.Refused("conversations.not_delivered");
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ic-bubble")));
        cut.Find("textarea").Input("Привіт");

        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            var mine = cut.Find(".ic-msg--mine");
            Assert.Contains("Привіт", mine.TextContent);
            Assert.Empty(mine.QuerySelectorAll(".ic-ticks"));
            Assert.Equal("Not delivered", cut.Find("[data-testid=chat-not-delivered]").TextContent.Trim());
            Assert.Empty(cut.FindAll(".ic-refusal"));
            Assert.True(string.IsNullOrEmpty(cut.Find("textarea").GetAttribute("value")));
        });

        // A message that came in the meantime re-reads the conversation: what was not delivered is still said.
        _broker.Publish(PlatformActorId.From(Actor), LiveSignalKind.ConversationMessage);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=chat-not-delivered]")));
    }

    [Fact]
    public void AFailedSend_ShowsThePlateWithRetry_KeepsTheText_AndRetrySendsTheSameText()
    {
        Thread(Header(), Msg("a"));
        _client.SendThrows = true;
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ic-bubble")));
        cut.Find("textarea").Input("Привіт");

        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll("[role=alert]"));
            Assert.Equal("Привіт", cut.Find("textarea").GetAttribute("value"));
        });

        _client.SendThrows = false;
        cut.Find("[role=alert] button").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Привіт", _client.LastSend!.Value.Text);
            Assert.Empty(cut.FindAll("[role=alert]"));
        });
    }

    [Fact]
    public void AMessageAboutAClass_ShowsItsCard_AsALinkToTheClass_WithTitleTimeAndPlace()
    {
        var classId = Guid.Parse("66666666-6666-6666-6666-666666666666");
        Thread(Header(), Msg("Чекаємо вас", card: new MessageCard("class",
            new ClassCard(classId, "Mat Pilates", new DateTimeOffset(2026, 10, 20, 7, 0, 0, TimeSpan.Zero), null, "Камерний зал", false))));

        var cut = RenderPane();

        cut.WaitForAssertion(() =>
        {
            var card = cut.Find("a.ic-class");
            Assert.Equal($"/me/event/{classId}", card.GetAttribute("href"));
            Assert.Equal("Mat Pilates", cut.Find(".ic-class-title").TextContent);
            Assert.Equal("Камерний зал", cut.Find(".ic-class-place").TextContent);
            Assert.NotEmpty(cut.Find(".ic-class-when").TextContent);
        });
    }

    [Fact]
    public void TheCardsPlaceLine_IsHallAndSpace_AndOnlineSaysOnlineAndNothingElse()
    {
        Thread(Header(), Msg("Очно", card: new MessageCard("class",
            new ClassCard(Guid.NewGuid(), "Mat Pilates", DateTimeOffset.UtcNow.AddDays(1), null, "Камерний зал", false, SpaceName: "Простір Дихання"))),
            Msg("Онлайн", card: new MessageCard("class",
            new ClassCard(Guid.NewGuid(), "Хатха", DateTimeOffset.UtcNow.AddDays(2), null, null, false, IsOnline: true, SpaceName: "Простір Дихання"))));

        var cut = RenderPane();

        cut.WaitForAssertion(() =>
        {
            var lines = cut.FindAll(".ic-class-place").Select(e => e.TextContent).ToArray();
            Assert.Equal(["Камерний зал · Простір Дихання", "online"], lines);
        });
    }

    [Fact]
    public void ASpaceWithNoHallOrPlace_StillShowsItsName_AndNoPriceIsEverShown()
    {
        Thread(Header(), Msg("Привіт", card: new MessageCard("class",
            new ClassCard(Guid.NewGuid(), "Mat Pilates", DateTimeOffset.UtcNow.AddDays(1), null, null, false, SpaceName: "Простір Дихання"))));

        var cut = RenderPane();

        cut.WaitForAssertion(() => Assert.Equal("Простір Дихання", cut.Find(".ic-class-place").TextContent));
        Assert.DoesNotContain("грн", cut.Find("a.ic-class").TextContent, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ACancelledClass_SaysSo_AndAPlaceIsOptional()
    {
        Thread(Header(), Msg("Скасовано", card: new MessageCard("class",
            new ClassCard(Guid.NewGuid(), "Mat Pilates", DateTimeOffset.UtcNow.AddDays(1), null, null, true))));

        var cut = RenderPane();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("cancelled", cut.Find(".ic-class-when").TextContent);
            Assert.Contains("ic-class--cancelled", cut.Find("a.ic-class").ClassName);
            Assert.Empty(cut.FindAll(".ic-class-place"));
        });
    }

    [Fact]
    public void AClassTheReaderMayNotSee_IsTheUnavailableLabel_NotALink_AndNamesNothing()
    {
        Thread(Header(), Msg("Дивись", card: new MessageCard("class", null)));

        var cut = RenderPane();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Class unavailable", cut.Find(".ic-class--gone").TextContent);
            Assert.Empty(cut.FindAll("a.ic-class"));
        });
    }

    [Fact]
    public void AMessageAboutNothing_ShowsNoCard()
    {
        Thread(Header(), Msg("Привіт"));

        var cut = RenderPane();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ic-bubble")));
        Assert.Empty(cut.FindAll(".ic-class"));
    }

    [Fact]
    public void ARetryThatIsRefused_ShowsTheServersWords_NotTheGeneralPlate()
    {
        Thread(Header(), Msg("a"));
        _client.SendThrows = true;
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ic-bubble")));
        cut.Find("textarea").Input("Привіт");
        cut.Find("form").Submit();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert] button")));

        _client.SendThrows = false;
        _client.SendResult = ConversationsResult<Guid>.Refused("conversations.no_basis");
        cut.Find("[role=alert] button").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("no longer connected", cut.Find(".ic-refusal").TextContent);
            Assert.Empty(cut.FindAll("[role=alert] button"));
        });
    }

    [Fact]
    public async Task ALateAnswerForThePreviousConversation_NeverDrawsOverTheOpenOne_AndASendGoesToTheOpenOne()
    {
        var other = Guid.Parse("55555555-5555-5555-5555-555555555555");
        var late = new TaskCompletionSource<ConversationsResult<ConversationThread>>();
        _client.OpenFor = (id, token) => id == Conversation
            ? late.Task
            : Task.FromResult(ConversationsResult<ConversationThread>.Success(
                new ConversationThread(Header(id: other, name: "Друга Розмова"), [Msg("з другої")], false, null)));

        var cut = RenderPane();
        cut.Render(p => p
            .Add(x => x.Value, Task.FromResult(new AuthenticationState(_user)))
            .AddChildContent<InboxConversation>(b => b.Add(x => x.ConversationId, other)));
        cut.WaitForAssertion(() => Assert.Equal("Друга Розмова", cut.Find(".ic-name").TextContent));

        late.SetResult(ConversationsResult<ConversationThread>.Success(
            new ConversationThread(Header(name: "Перша Розмова"), [Msg("з першої")], false, null)));
        await Task.Delay(100);

        Assert.Equal("Друга Розмова", cut.Find(".ic-name").TextContent);
        Assert.Equal(["з другої"], cut.FindAll(".ic-bubble").Select(b => b.TextContent));

        cut.Find("textarea").Input("Привіт");
        cut.Find("form").Submit();
        cut.WaitForAssertion(() => Assert.Equal(other, _client.LastSendConversation));
    }

    [Fact]
    public void WhenALiveReadComesBack_TheOlderPagesAlreadyPulledInStay()
    {
        var t0 = DateTimeOffset.UtcNow.AddHours(-3);
        _client.Thread = new ConversationThread(Header(), [Msg("нове", at: t0.AddHours(1))], true, "token-1");
        _client.Older = new ConversationThread(Header(), [Msg("старе", at: t0)], false, null);
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ic-bubble")));
        cut.Find("button.ic-older").Click();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ic-bubble").Count));

        _client.Thread = new ConversationThread(Header(), [Msg("нове", at: t0.AddHours(1)), Msg("ще новіше", at: t0.AddHours(2))], true, "token-1");
        cut.Find("textarea").Input("x");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Equal(["старе", "нове", "ще новіше"], cut.FindAll(".ic-bubble").Select(b => b.TextContent)));
        Assert.Empty(cut.FindAll("button.ic-older"));
    }

    [Fact]
    public void WhenTheThreadIsReadOnly_TheInputIsReplacedByOneLine()
    {
        Thread(Header(readOnly: true), Msg("a"));

        var cut = RenderPane();

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("textarea"));
            Assert.Empty(cut.FindAll("button.ic-send"));
            Assert.Contains("read-only", cut.Find(".ic-readonly").TextContent);
        });
    }

    [Fact]
    public void ANotFoundConversation_SaysSo_AndOffersNoInput()
    {
        _client.Thread = null;

        var cut = RenderPane();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Conversation not found", cut.Markup);
            Assert.Empty(cut.FindAll("textarea"));
        });
    }

    [Fact]
    public void AFailedLoad_ShowsTheErrorStateWithRetry()
    {
        _client.OpenThrows = true;
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.Contains("Retry", cut.Markup, StringComparison.OrdinalIgnoreCase));
        // #13917 — the head with «‹» is a loaded conversation's: without a link a phone has no way back to the list.
        Assert.Equal("/me/messages", cut.Find(".ic-back-link--phone").GetAttribute("href"));

        _client.OpenThrows = false;
        Thread(Header(), Msg("a"));
        cut.Find("button").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ic-bubble")));
        Assert.Empty(cut.FindAll(".ic-back-link"));
    }

    [Fact]
    public void OpeningAConversationWhoseNewestMessageIsTheOtherSides_MarksItRead_OnceAndTellsTheList()
    {
        var newest = DateTimeOffset.UtcNow.AddMinutes(-2);
        Thread(Header(Studio, "Flow Studio"), Msg("a", at: newest.AddMinutes(-5)), Msg("b", at: newest));
        var reads = 0;
        var bellReads = 0;
        Services.GetRequiredService<FlowOS.Web.Notifications.NotificationReadSignal>().Changed += () => bellReads++;

        RenderPane(b => b.Add(x => x.OnRead, EventCallback.Factory.Create(this, () => reads++)));

        Assert.Single(_client.Marks);
        Assert.Equal((Studio, newest), (_client.Marks[0].Space!.Value, _client.Marks[0].ReadUpTo));
        Assert.Equal(1, reads);
        Assert.Equal(1, bellReads);
    }

    [Fact]
    public void WhenTheNewestMessageIsMine_NothingIsMarked()
    {
        Thread(Header(), Msg("a"), Msg("моє", mine: true));

        RenderPane();

        Assert.Empty(_client.Marks);
    }

    private Task SignalAsync() => _broker.PublishAsync(
        LiveSignalScope.ForActor(new PlatformActorId(Actor)), new LiveSignal(LiveSignalKind.ConversationMessage, Conversation), CancellationToken.None).AsTask();

    // #13892 — the app reads again by a clock, on a phone's connection: a failed one must not take the open conversation away.
    [Fact]
    public async Task ASignalWhoseReadFails_KeepsTheConversationOnScreen()
    {
        Thread(Header(), Msg("привіт"));
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ic-msg")));

        _client.OpenThrows = true;
        await SignalAsync();

        cut.WaitForAssertion(() => Assert.Equal(2, _client.Opens));
        Assert.Equal("привіт", cut.Find(".ic-bubble").TextContent);
    }

    // A read asked before a message was sent answers after it: the message stays on the screen.
    [Fact]
    public async Task AnAnswerThatComesLate_DoesNotTakeASentMessageAway()
    {
        var first = Msg("привіт", at: new DateTimeOffset(2026, 11, 3, 12, 0, 0, TimeSpan.Zero));
        Thread(Header(), first);
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ic-msg")));
        var before = _client.Thread!;
        var late = new TaskCompletionSource<ConversationsResult<ConversationThread>>();
        _client.OpenFor = (_, _) => late.Task;
        await SignalAsync();
        cut.WaitForAssertion(() => Assert.Equal(2, _client.Opens));

        _client.OpenFor = null;
        Thread(Header(), first, Msg("іду", mine: true));
        cut.Find(".ic-field").Input("іду");
        cut.Find(".ic-send").Click();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ic-msg").Count));
        await cut.InvokeAsync(() => late.SetResult(ConversationsResult<ConversationThread>.Success(before)));

        Assert.Equal(["привіт", "іду"], cut.FindAll(".ic-bubble").Select(b => b.TextContent));
    }

    // The host of the page may know what a failure means (the app: a spent session, a conversation the web draws); then the page says nothing.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFailedOpening_IsOfferedToTheHostFirst(bool dealtWith)
    {
        _client.OpenThrows = true;
        Exception? told = null;

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(x => x.Value, Task.FromResult(new AuthenticationState(_user)))
            .AddChildContent<CascadingValue<FlowOS.Web.Components.ScreenFailure>>(f => f
                .Add(x => x.Value, e =>
                {
                    told = e;
                    return dealtWith;
                })
                .AddChildContent<InboxConversation>(b => b.Add(x => x.ConversationId, Conversation))));

        cut.WaitForAssertion(() => Assert.Equal("boom", told?.Message));
        Assert.Equal(dealtWith ? 0 : 1, cut.FindComponents<FlowOS.Web.Components.Shared.FlowErrorState>().Count);
    }

    [Fact]
    public async Task ASignal_ReadsAgain_AndTheNewMessageAppears_WithoutAGapInTheMarks()
    {
        var first = Msg("перше", at: DateTimeOffset.UtcNow.AddMinutes(-9));
        Thread(Header(), first);
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ic-bubble")));

        Thread(Header(), first, Msg("нове", at: DateTimeOffset.UtcNow.AddMinutes(-1)));
        await _broker.PublishAsync(
            LiveSignalScope.ForActor(new PlatformActorId(Actor)), new LiveSignal(LiveSignalKind.ConversationMessage, Conversation), CancellationToken.None);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ic-bubble").Count));
        Assert.Equal(2, _client.Marks.Count);
    }

    [Fact]
    public void WhenThereAreOlderMessages_AButtonLoadsThemAndPutsThemFirst()
    {
        _client.Thread = new ConversationThread(Header(), [Msg("нове")], true, "token-1");
        _client.Older = new ConversationThread(Header(), [Msg("старе")], false, null);
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ic-bubble")));

        cut.Find("button.ic-older").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(["старе", "нове"], cut.FindAll(".ic-bubble").Select(b => b.TextContent));
            Assert.Empty(cut.FindAll("button.ic-older"));
            Assert.Equal("token-1", _client.LastOlderToken);
        });
    }

    // #13898: the search reaches an older hit through the same page the key is already reading; two answers are one page.
    [Fact]
    public async Task WhenTheKeyAndTheSearchAskForOnePage_ItIsShownOnce()
    {
        var t0 = new DateTimeOffset(2027, 1, 4, 9, 0, 0, TimeSpan.Zero);
        var old = Msg("старе", at: t0);
        var page = new TaskCompletionSource<ConversationsResult<ConversationThread>>();
        var shown = new ConversationThread(Header(), [Msg("нове", at: t0.AddHours(1))], true, "token-1");
        var pagesAsked = 0;
        _client.OpenFor = (_, token) =>
        {
            if (token is null)
                return Task.FromResult(ConversationsResult<ConversationThread>.Success(shown));
            pagesAsked++;
            return page.Task;
        };
        _client.SearchHits = [new ChatSearchHit(old.Id, old.SentAt)];
        var cut = RenderPane();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.ic-older")));

        cut.Find("button.ic-older").Click();
        cut.Find("[data-testid=chat-search-open]").Click();
        cut.Find("[data-testid=chat-search-field]").Input("старе");
        Assert.True(SpinWait.SpinUntil(() => pagesAsked == 2, TimeSpan.FromSeconds(10)));
        await cut.InvokeAsync(() => page.SetResult(ConversationsResult<ConversationThread>.Success(new ConversationThread(Header(), [old], true, "token-0"))));

        cut.WaitForAssertion(() => Assert.Equal(["старе", "нове"], cut.FindAll(".ic-bubble").Select(b => b.TextContent)));
    }

    private sealed class FixedUser(ClaimsPrincipal user) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(user));
    }

    private sealed class FakeTemplates : IUserTemplatesClient
    {
        public List<UserTemplateRow> Rows { get; } = [];
        public Guid? LastListedForSpace { get; private set; }
        public (string? Title, string? Body, Guid? Space)? Created { get; private set; }
        public string? RefuseWith { get; set; }

        public Task<ConversationsResult<IReadOnlyList<UserTemplateRow>>> ListAsync(Guid actorId, Guid? actingForSpaceId, CancellationToken cancellationToken)
        {
            LastListedForSpace = actingForSpaceId;
            return Task.FromResult(ConversationsResult<IReadOnlyList<UserTemplateRow>>.Success([.. Rows]));
        }

        public Task<ConversationsResult<Guid>> CreateAsync(Guid actorId, Guid? actingForSpaceId, string? title, string? body, CancellationToken cancellationToken)
        {
            if (RefuseWith is { } key)
                return Task.FromResult(ConversationsResult<Guid>.Refused(key));
            Created = (title, body, actingForSpaceId);
            var id = Guid.NewGuid();
            Rows.Add(new UserTemplateRow(id, title ?? string.Empty, body ?? string.Empty, []));
            return Task.FromResult(ConversationsResult<Guid>.Success(id));
        }

        public Task<ConversationsResult<bool>> UpdateAsync(Guid actorId, Guid? actingForSpaceId, Guid templateId, string? title, string? body, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<bool>.Success(true));

        public Task<ConversationsResult<bool>> DeleteAsync(Guid actorId, Guid? actingForSpaceId, Guid templateId, CancellationToken cancellationToken)
        {
            Rows.RemoveAll(r => r.Id == templateId);
            return Task.FromResult(ConversationsResult<bool>.Success(true));
        }
    }

    private sealed class FakeClient : IConversationsClient
    {
        public ConversationsResult<NewConversationView>? PrepareResult { get; set; }
        public ConversationsResult<Guid>? StartResult { get; set; }
        public (Guid? Space, Guid With)? LastPrepared { get; private set; }
        public (Guid? Space, Guid With, string? Text)? LastStart { get; private set; }

        public (Guid Space, string? Text)? LastSpaceStart { get; private set; }
        public ConversationContextRef? LastSpaceContext { get; private set; }
        public TeacherCard? OwnCard { get; set; }

        public Task<TeacherCard?> GetOwnTeacherCardAsync(Guid actorId, CancellationToken cancellationToken) => Task.FromResult(OwnCard);
        public Guid? LastPreparedSpace { get; private set; }

        // D52-H1 (#9746): what a search inside the chat answers, and what was asked.
        public IReadOnlyList<ChatSearchHit> SearchHits { get; set; } = [];

        public List<string?> Searched { get; } = [];

        public Task<ConversationsResult<IReadOnlyList<ChatSearchHit>>> SearchAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, Guid conversationId, string? text, CancellationToken cancellationToken)
        {
            Searched.Add(text);
            return Task.FromResult(ConversationsResult<IReadOnlyList<ChatSearchHit>>.Success(SearchHits));
        }


        public Task<ConversationsResult<IReadOnlyList<NewChatCandidate>>> ListNewChatCandidatesAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<IReadOnlyList<NewChatCandidate>>.Success([]));

        public Task<ConversationsResult<NewConversationView>> PrepareNewWithSpaceAsync(Guid actorId, Guid counterpartSpaceId, CancellationToken cancellationToken)
        {
            LastPreparedSpace = counterpartSpaceId;
            return Task.FromResult(PrepareResult ?? ConversationsResult<NewConversationView>.NotFound());
        }

        public ConversationsResult<NewConversationView>? SupportPrepared { get; set; }

        public Guid? LastSupportPreparedFor { get; private set; }

        public Task<ConversationsResult<NewConversationView>> PrepareNewSupportAsync(Guid actorId, Guid? actingForSpaceId, CancellationToken cancellationToken)
        {
            LastSupportPreparedFor = actingForSpaceId;
            return Task.FromResult(SupportPrepared ?? ConversationsResult<NewConversationView>.NotFound());
        }

        public (Guid? ActingForSpaceId, string? Text)? LastSupportSend { get; private set; }

        public Task<ConversationsResult<Guid>> SendToSupportAsync(Guid actorId, Guid? actingForSpaceId, string? text, CancellationToken cancellationToken)
        {
            LastSupportSend = (actingForSpaceId, text);
            return Task.FromResult(StartResult ?? ConversationsResult<Guid>.NotFound());
        }

        public Task<ConversationsResult<Guid>> StartWithSpaceAsync(Guid actorId, Guid counterpartSpaceId, string? text, ConversationContextRef? context, CancellationToken cancellationToken)
        {
            LastSpaceStart = (counterpartSpaceId, text);
            LastSpaceContext = context;
            return Task.FromResult(StartResult ?? ConversationsResult<Guid>.NotFound());
        }

        public Task<ConversationsResult<NewConversationView>> PrepareNewAsync(Guid actorId, Guid? actingForSpaceId, Guid counterpartPersonId, CancellationToken cancellationToken)
        {
            LastPrepared = (actingForSpaceId, counterpartPersonId);
            return Task.FromResult(PrepareResult ?? ConversationsResult<NewConversationView>.NotFound());
        }

        public Task<ConversationsResult<Guid>> StartAsync(Guid actorId, Guid? actingForSpaceId, Guid counterpartPersonId, string? text, CancellationToken cancellationToken)
        {
            LastStart = (actingForSpaceId, counterpartPersonId, text);
            return Task.FromResult(StartResult ?? ConversationsResult<Guid>.NotFound());
        }

        public ConversationThread? Thread { get; set; }
        public ConversationThread? Older { get; set; }
        public bool OpenThrows { get; set; }
        public bool SendThrows { get; set; }
        public ConversationsResult<Guid>? SendResult { get; set; }
        public int Opens { get; private set; }
        public string? LastOlderToken { get; private set; }
        public (Guid Actor, Guid? Space, string Text)? LastSend { get; private set; }
        public List<(Guid? Space, DateTimeOffset ReadUpTo)> Marks { get; } = [];

        public Task<ConversationsResult<IReadOnlyList<ConversationRow>>> ListAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<IReadOnlyList<ConversationRow>>.Success([]));

        public Task<ConversationsResult<int>> UnreadAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<int>.Success(0));

        public Func<Guid, string?, Task<ConversationsResult<ConversationThread>>>? OpenFor { get; set; }
        public Guid? LastSendConversation { get; private set; }

        public Task<ConversationsResult<ConversationThread>> OpenAsync(
            Guid actorId, IReadOnlyCollection<Guid> spaceIds, Guid conversationId, string? olderThanToken, CancellationToken cancellationToken)
        {
            Opens++;
            if (OpenFor is not null)
                return OpenFor(conversationId, olderThanToken);
            if (OpenThrows)
                throw new InvalidOperationException("boom");

            if (olderThanToken is not null)
            {
                LastOlderToken = olderThanToken;
                return Task.FromResult(ConversationsResult<ConversationThread>.Success(Older!));
            }

            return Task.FromResult(Thread is null ? ConversationsResult<ConversationThread>.NotFound() : ConversationsResult<ConversationThread>.Success(Thread));
        }

        public Task<ConversationsResult<Guid>> SendAsync(Guid actorId, Guid? actingForSpaceId, Guid conversationId, string? text, FlowOS.Web.Conversations.ConversationContextRef? context, CancellationToken cancellationToken)
        {
            if (SendThrows)
                throw new InvalidOperationException("boom");

            LastSend = (actorId, actingForSpaceId, text ?? string.Empty);
            LastSendConversation = conversationId;
            return Task.FromResult(SendResult ?? ConversationsResult<Guid>.Success(Guid.NewGuid()));
        }

        public List<(Guid? Space, bool Blocked)> Blocks { get; } = [];

        public Task<ConversationsResult<Guid>> ReportAsync(
            Guid actorId, Guid? actingForSpaceId, Guid conversationId, Guid? messageId, FlowOS.Modules.Conversations.Domain.ValueObjects.MessageReportReason reason, string? details, CancellationToken cancellationToken)
        {
            Reports.Add((actingForSpaceId, messageId, reason, details));
            return Task.FromResult(ReportResult ?? ConversationsResult<Guid>.Success(SupportThread));
        }

        public List<(Guid? Space, Guid? Message, MessageReportReason Reason, string? Details)> Reports { get; } = [];

        public ConversationsResult<Guid>? ReportResult { get; set; }

        public ConversationsResult<bool>? BlockResult { get; set; }

        public Task<ConversationsResult<bool>> SetBlockedAsync(Guid actorId, Guid? actingForSpaceId, Guid conversationId, bool blocked, CancellationToken cancellationToken)
        {
            Blocks.Add((actingForSpaceId, blocked));
            if (BlockResult is { } refused)
                return Task.FromResult(refused);

            Thread = Thread! with { Header = Thread.Header with { IsBlockedByMe = blocked } };
            return Task.FromResult(ConversationsResult<bool>.Success(true));
        }

        public Task<ConversationsResult<bool>> MarkReadAsync(Guid actorId, Guid? actingForSpaceId, Guid conversationId, DateTimeOffset readUpTo, CancellationToken cancellationToken)
        {
            Marks.Add((actingForSpaceId, readUpTo));
            return Task.FromResult(ConversationsResult<bool>.Success(true));
        }
    }
}
