// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Web.Components.Pages.Notifications;
using FlowOS.Web.Conversations;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #9400 (3a, DEC-397) — the team chat of a space: the header with the space and its members, the stream with the author above every incoming bubble, my own bubbles marked, the send into the
// space shown on screen, the read mark, and the one «not found» for an id that is no team chat or is not the reader's (INV-PRIV-003).
public sealed class TeamChatPaneTests : FlowOSTestContext
{
    private static readonly Guid Actor = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Studio = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid Chat = Guid.Parse("55555555-5555-5555-5555-555555555555");

    private static readonly DateTimeOffset Noon = new(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeTeamChatClient _client = new();
    private readonly FakeTemplates _templates = new();
    private readonly ClaimsPrincipal _user;

    public TeamChatPaneTests()
    {
        _user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("platform_actor_id", Actor.ToString())], "test"));
        Services.AddSingleton<ITeamChatClient>(_client);
        Services.AddSingleton<IUserTemplatesClient>(_templates);
        // The pane attaches the small keys module of «@» (team-mention.js); the keys are the browser's, so here a call to it simply returns nothing.
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private static TeamChatMessage Msg(string text, bool mine = false, string? author = "Марія Бондар", bool forSpace = false, bool redacted = false, DateTimeOffset? at = null) =>
        new(Guid.NewGuid(), mine ? Actor : Guid.NewGuid(), author, mine, forSpace, text, redacted, at ?? Noon);

    private static TeamChatThread Thread(Guid? chat, int members = 5, string[]? names = null, params TeamChatMessage[] messages) =>
        new(chat, Studio, "Простір Дихання", null, members, names ?? ["Олена", "Марія"], messages, false, null, 0);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPane(Guid? chat, Guid? space = null) =>
        Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(x => x.Value, Task.FromResult(new AuthenticationState(_user)))
            .AddChildContent<TeamChatPane>(b =>
            {
                b.Add(x => x.ChatId, chat);
                b.Add(x => x.NewSpace, space);
            }));

    [Fact]
    public void TheHeaderNamesTheTeamAndCountsItsMembers_AndTheNamesAreFirstNames()
    {
        _client.Threads[Chat] = Thread(Chat, 5, ["Олена", "Марія"], Msg("Привіт"));

        var cut = RenderPane(Chat);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Team · Простір Дихання", cut.Find(".tc-name").TextContent);
            Assert.StartsWith("5 members", cut.Find(".tc-members").TextContent);
            Assert.Equal(" · Олена, Марія", cut.Find(".tc-member-names").TextContent);
        });
    }

    // D52-H1 (#9746; boards ChatSearch / DeskChatSearch / ChatSearchDark): the team chat is searched the same way — the magnifier, the field, the lit hits, the count, «Готово». The input row is only hidden, so
    // the mention keys stay attached to its field.
    [Fact]
    public void TheMagnifier_OpensTheSearchOfTheTeamChat_TheHitsAreLitAndCounted_AndDoneGivesTheHeadBack()
    {
        var hit = Msg("Світлий зал завтра на прибиранні", at: Noon);
        _client.Threads[Chat] = Thread(Chat, 3, [], hit, Msg("Дякую", at: Noon.AddMinutes(5)));
        _client.SearchHits = [new ChatSearchHit(hit.Id, hit.SentAt)];
        var cut = RenderPane(Chat);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=chat-search-open]")));

        cut.Find("[data-testid=chat-search-open]").Click();
        cut.Find("[data-testid=chat-search-field]").Input("зал");

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(["зал"], _client.Searched);
            Assert.Equal("зал", Assert.Single(cut.FindAll("mark")).TextContent);
            Assert.Equal("1 of 1", cut.Find("[data-testid=chat-search-count]").TextContent);
            Assert.NotNull(cut.Find("form.tc-input").GetAttribute("hidden"));
            Assert.Empty(cut.FindAll(".tc-name"));
        });

        cut.Find("[data-testid=chat-search-done]").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("[data-testid=chat-search-field]"));
            Assert.Null(cut.Find("form.tc-input").GetAttribute("hidden"));
            Assert.NotEmpty(cut.FindAll(".tc-name"));
        });
    }

    [Fact]
    public void ATeamChatWithNoIdYet_HasNoMagnifier_ThereIsNothingToSearch()
    {
        _client.EmptySpaces[Studio] = Thread(null, 3, []);

        var cut = RenderPane(null, Studio);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".tc-name")));
        Assert.Empty(cut.FindAll("[data-testid=chat-search-open]"));
    }

    [Fact]
    public void AnIncomingBubbleNamesItsAuthor_AMineDoesNot_AndAForTheSpaceOneSaysSo()
    {
        _client.Threads[Chat] = Thread(Chat, 3, [], Msg("від колеги"), Msg("моє", mine: true), Msg("від імені простору", author: "Олена Коваль", forSpace: true));

        var cut = RenderPane(Chat);

        cut.WaitForAssertion(() =>
        {
            var bubbles = cut.FindAll(".tc-msg");
            Assert.Equal(3, bubbles.Count);
            Assert.Equal("Марія Бондар", bubbles[0].QuerySelector(".tc-author")!.TextContent);
            Assert.Null(bubbles[1].QuerySelector(".tc-author"));
            Assert.Contains("tc-msg--mine", bubbles[1].ClassName);
            Assert.Equal("Олена Коваль · for the space", bubbles[2].QuerySelector(".tc-author")!.TextContent);
        });
    }

    [Fact]
    public void MyMessage_HasOneTick_UntilAnotherMemberHasReadIt_ThenTwo_AndAnIncomingOneHasNone()
    {
        var sentAt = Noon.AddMinutes(-10);
        var thread = Thread(Chat, 3, [], Msg("чуже", at: sentAt.AddMinutes(-5)), Msg("моє", mine: true, at: sentAt));
        _client.Threads[Chat] = thread;
        var cut = RenderPane(Chat);
        cut.WaitForAssertion(() =>
        {
            var bubbles = cut.FindAll(".tc-msg");
            Assert.Empty(bubbles[0].QuerySelectorAll(".tc-ticks"));
            Assert.Empty(cut.FindAll(".tc-ticks--read"));
            Assert.Equal("Sent", bubbles[1].QuerySelector(".tc-ticks")!.GetAttribute("aria-label"));
        });

        _client.Threads[Chat] = thread with { OthersReadUpTo = sentAt };
        var read = RenderPane(Chat);

        read.WaitForAssertion(() => Assert.Equal("Read", read.Find(".tc-msg--mine .tc-ticks--read").GetAttribute("aria-label")));
    }

    [Fact]
    public void AMessageAboutAClass_ShowsTheClassAsAQuoteAboveTheText_AndAnUnavailableOneOneLabel()
    {
        var card = new ClassCard(Guid.NewGuid(), "Ранкова хатха", Noon.AddDays(1), Noon.AddDays(1).AddHours(1), "Камерний зал", false, false, "Простір Дихання");
        var about = Msg("Хто може підмінити?") with { Card = new MessageCard("class", card) };
        var gone = Msg("Те, що не бачу") with { Card = new MessageCard("class", null) };
        _client.Threads[Chat] = Thread(Chat, 3, [], about, gone);

        var cut = RenderPane(Chat);

        cut.WaitForAssertion(() =>
        {
            var bubbles = cut.FindAll(".tc-bubble");
            Assert.Equal("Ранкова хатха", bubbles[0].QuerySelector(".ic-class-title")!.TextContent);
            Assert.Equal("Камерний зал · Простір Дихання", bubbles[0].QuerySelector(".ic-class-place")!.TextContent);
            Assert.True(bubbles[0].InnerHtml.IndexOf("ic-class", StringComparison.Ordinal) < bubbles[0].InnerHtml.IndexOf("tc-text", StringComparison.Ordinal));   // the quote is above the text
            Assert.Contains("ic-class--gone", bubbles[1].QuerySelector(".ic-class")!.ClassName);
            Assert.Empty(bubbles[1].QuerySelectorAll("a.ic-class"));   // the unavailable label is no link
        });
    }

    [Fact]
    public void TheTemplatesKey_PoursTheChosenTemplateIntoTheField_AsADraft_AndSendsNothing()
    {
        _templates.Rows.Add(new UserTemplateRow(Guid.NewGuid(), "Зал зайнятий", "Колеги, {{space}}: зал зайнятий", ["space"]));
        _client.Threads[Chat] = Thread(Chat, 3, [], Msg("привіт"));
        var cut = RenderPane(Chat);
        cut.WaitForAssertion(() => cut.Find("button.tc-tpl"));

        cut.Find("button.tc-tpl").Click();
        cut.WaitForAssertion(() => Assert.Equal("Зал зайнятий", cut.Find(".tp-row-title").TextContent));
        cut.Find(".tp-pick").Click();

        cut.WaitForAssertion(() => Assert.Equal("Колеги, Простір Дихання: зал зайнятий", cut.Find(".tc-field").GetAttribute("value")));
        Assert.Empty(cut.FindAll(".tp"));
        Assert.Empty(_client.Sent);
    }

    [Fact]
    public void AnOwnerOrAdministratorSeesTheSpacesTemplates_ATeacherTheirOwn()
    {
        _client.Threads[Chat] = Thread(Chat, 3, [], Msg("привіт")) with { MayWriteForSpace = true };
        var owner = RenderPane(Chat);
        owner.WaitForAssertion(() => owner.Find("button.tc-tpl"));
        owner.Find("button.tc-tpl").Click();
        owner.WaitForAssertion(() => Assert.Equal(Studio, _templates.LastListedForSpace));

        _templates.Reset();
        _client.Threads[Chat] = Thread(Chat, 3, [], Msg("привіт"));
        var teacher = RenderPane(Chat);
        teacher.WaitForAssertion(() => teacher.Find("button.tc-tpl"));
        teacher.Find("button.tc-tpl").Click();
        teacher.WaitForAssertion(() => Assert.True(_templates.Listed && _templates.LastListedForSpace is null));
    }

    [Fact]
    public void ARedactedMessage_SaysItWasDeleted_AndNamesNoOne()
    {
        _client.Threads[Chat] = Thread(Chat, 2, [], Msg("секрет", author: null, redacted: true));

        var cut = RenderPane(Chat);

        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("секрет", cut.Markup);
            Assert.Equal("Message deleted", cut.Find(".tc-text").TextContent.Trim(), ignoreCase: true);
        });
    }

    [Fact]
    public void OpeningTheChat_MarksItReadUpToTheNewestIncomingMessage()
    {
        var newest = Noon.AddMinutes(-3);
        _client.Threads[Chat] = Thread(Chat, 2, [], Msg("раніше", at: newest.AddMinutes(-5)), Msg("нове", at: newest));

        RenderPane(Chat);

        Assert.Equal([(Studio, newest)], _client.Marked);
    }

    [Fact]
    public void WhenTheNewestMessageIsMine_NothingIsMarked()
    {
        _client.Threads[Chat] = Thread(Chat, 2, [], Msg("моє", mine: true));

        var cut = RenderPane(Chat);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".tc-msg")));
        Assert.Empty(_client.Marked);
    }

    [Fact]
    public void SendingGoesIntoTheSpaceOfTheChatOnScreen_AndClearsTheField()
    {
        _client.Threads[Chat] = Thread(Chat, 2, [], Msg("привіт"));
        var cut = RenderPane(Chat);
        cut.WaitForAssertion(() => cut.Find(".tc-field"));

        cut.Find(".tc-field").Input("Дякую, беру");
        cut.Find(".tc-input").Submit();

        Assert.Equal([(Studio, "Дякую, беру")], _client.Sent);
        cut.WaitForAssertion(() => Assert.Equal(string.Empty, cut.Find(".tc-field").GetAttribute("value") ?? string.Empty));
    }

    [Fact]
    public void ASendIsDisabledWhileTheFieldIsEmpty()
    {
        _client.Threads[Chat] = Thread(Chat, 2, [], Msg("привіт"));

        var cut = RenderPane(Chat);

        cut.WaitForAssertion(() => Assert.True(cut.Find(".tc-send").HasAttribute("disabled")));
    }

    [Fact]
    public void ARefusedSend_ShowsTheServersOwnWords_AndKeepsTheText()
    {
        _client.Threads[Chat] = Thread(Chat, 2, [], Msg("привіт"));
        _client.SendResult = ConversationsResult<Guid>.Refused("conversations.not_a_participant");
        var cut = RenderPane(Chat);
        cut.WaitForAssertion(() => cut.Find(".tc-field"));

        cut.Find(".tc-field").Input("текст");
        cut.Find(".tc-input").Submit();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.Find(".tc-refusal").TextContent));
        Assert.Equal("текст", cut.Find(".tc-field").GetAttribute("value"));
    }

    [Fact]
    public void AnIdThatIsNoTeamChatOrNotTheReaders_IsTheOneNotFound_WithNoThreadDrawn()
    {
        var cut = RenderPane(Guid.NewGuid());

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".tc-head"));
            Assert.NotEmpty(cut.FindAll(".tc-back-link"));
        });
    }

    // #13917 — the head with «‹» is a loaded chat's: without a link a phone has no way back to the list.
    [Fact]
    public void AFailedLoad_KeepsAWayBackToTheList_BesideTheRetry()
    {
        _client.OpenThrows = true;
        var cut = RenderPane(Chat);
        cut.WaitForAssertion(() => Assert.Equal("/me/messages", cut.Find(".tc-back-link--phone").GetAttribute("href")));

        _client.OpenThrows = false;
        _client.Threads[Chat] = Thread(Chat, 5, [], Msg("Привіт"));
        cut.Find("button").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".tc-text")));
        Assert.Empty(cut.FindAll(".tc-back-link"));
    }

    [Fact]
    public void ASpaceBeforeItsFirstMessage_OpensEmpty_AndTheFirstSendGoesIntoIt()
    {
        _client.EmptySpaces[Studio] = Thread(null, 4, [], []);
        var cut = RenderPane(null, Studio);
        cut.WaitForAssertion(() => cut.Find(".tc-field"));

        cut.Find(".tc-field").Input("перше");
        cut.Find(".tc-input").Submit();

        Assert.Equal([(Studio, "перше")], _client.Sent);
    }

    [Fact]
    public void TheMemberCount_FollowsTheUkrainianPlural_InTheNamesOfItsKeys()
    {
        _client.Threads[Chat] = Thread(Chat, 1, [], Msg("привіт"));

        var cut = RenderPane(Chat);

        cut.WaitForAssertion(() => Assert.StartsWith("1 member", cut.Find(".tc-members").TextContent));
    }

    // #11443 (the hotspot «TeamChatPane.LoadOlderAsync», complexity 24, 0 % of it ran): the key above the stream reads the page the thread names and puts it ABOVE what is shown; the key is held while the read runs;
    // a refused read changes nothing; and a read that finishes after the person moved to another chat adds nothing to that chat.
    private static readonly Guid OtherChat = Guid.Parse("66666666-6666-6666-6666-666666666666");

    private static string[] Texts(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) => [.. cut.FindAll(".tc-text").Select(e => e.TextContent)];

    private static TeamChatThread WithOlder(TeamChatThread thread, string? token, bool hasOlder = true) => thread with { HasOlder = hasOlder, OlderBeforeToken = token };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheOlderKey_IsDrawnOnlyWhileThereIsAnOlderPage(bool hasOlder)
    {
        _client.Threads[Chat] = WithOlder(Thread(Chat, 3, [], Msg("Нове")), hasOlder ? "t1" : null, hasOlder);

        var cut = RenderPane(Chat);

        cut.WaitForAssertion(() => Assert.Equal(["Нове"], Texts(cut)));
        Assert.Equal(hasOlder ? 1 : 0, cut.FindAll(".tc-older").Count);
    }

    [Fact]
    public void ThePageTheThreadNames_IsReadAndPutAboveWhatIsShown_AndTheKeyStaysWhileThereIsMore()
    {
        _client.Threads[Chat] = WithOlder(Thread(Chat, 3, [], Msg("Третє", at: Noon), Msg("Четверте", at: Noon.AddMinutes(1))), "t1");
        _client.OlderPages["t1"] = WithOlder(Thread(Chat, 3, [], Msg("Перше", at: Noon.AddHours(-2)), Msg("Друге", at: Noon.AddHours(-1))), "t0");
        var cut = RenderPane(Chat);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".tc-older")));

        cut.Find(".tc-older").Click();

        cut.WaitForAssertion(() => Assert.Equal(["Перше", "Друге", "Третє", "Четверте"], Texts(cut)));
        Assert.Equal(["t1"], _client.OlderRequested);
        Assert.Single(cut.FindAll(".tc-older"));
    }

    [Fact]
    public void WhenTheOlderPageIsTheLast_TheKeyGoes()
    {
        _client.Threads[Chat] = WithOlder(Thread(Chat, 3, [], Msg("Друге", at: Noon)), "t1");
        _client.OlderPages["t1"] = WithOlder(Thread(Chat, 3, [], Msg("Перше", at: Noon.AddHours(-1))), null, hasOlder: false);
        var cut = RenderPane(Chat);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".tc-older")));

        cut.Find(".tc-older").Click();

        cut.WaitForAssertion(() => Assert.Equal(["Перше", "Друге"], Texts(cut)));
        Assert.Empty(cut.FindAll(".tc-older"));
    }

    [Fact]
    public void ARefusedRead_ChangesNothing_AndGivesTheKeyBack()
    {
        _client.Threads[Chat] = WithOlder(Thread(Chat, 3, [], Msg("Нове")), "t1");
        var cut = RenderPane(Chat);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".tc-older")));

        cut.Find(".tc-older").Click();

        cut.WaitForAssertion(() => Assert.Equal(["t1"], _client.OlderRequested));
        cut.WaitForAssertion(() => Assert.False(cut.Find(".tc-older").HasAttribute("disabled")));
        Assert.Equal(["Нове"], Texts(cut));
    }

    [Fact]
    public void AThreadWithMoreButNoTokenToAskFor_ReadsNothing()
    {
        _client.Threads[Chat] = WithOlder(Thread(Chat, 3, [], Msg("Нове")), null);
        var cut = RenderPane(Chat);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".tc-older")));

        cut.Find(".tc-older").Click();

        Assert.Empty(_client.OlderRequested);
        Assert.Equal(["Нове"], Texts(cut));
        Assert.False(cut.Find(".tc-older").HasAttribute("disabled"));
    }

    // #13898: the search reaches an older hit through the same page the key is already reading; two answers are one page.
    [Fact]
    public async Task WhenTheKeyAndTheSearchAskForOnePage_ItIsShownOnce()
    {
        var old = Msg("Перше", at: Noon.AddHours(-1));
        _client.Threads[Chat] = WithOlder(Thread(Chat, 3, [], Msg("Друге", at: Noon)), "t1");
        _client.SearchHits = [new ChatSearchHit(old.Id, old.SentAt)];
        var gate = new TaskCompletionSource<ConversationsResult<TeamChatThread>>();
        _client.OlderGate = gate;
        var cut = RenderPane(Chat);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".tc-older")));

        cut.Find(".tc-older").Click();
        cut.Find("[data-testid=chat-search-open]").Click();
        cut.Find("[data-testid=chat-search-field]").Input("Перше");
        Assert.True(SpinWait.SpinUntil(() => _client.OlderRequested.Count == 2, TimeSpan.FromSeconds(10)));
        await cut.InvokeAsync(() => gate.SetResult(ConversationsResult<TeamChatThread>.Success(WithOlder(Thread(Chat, 3, [], old), "t0"))));

        cut.WaitForAssertion(() => Assert.Equal(["Перше", "Друге"], Texts(cut)));
    }

    [Fact]
    public void TheKey_IsHeldWhileTheReadRuns_AndGivenBackWhenItEnds()
    {
        _client.Threads[Chat] = WithOlder(Thread(Chat, 3, [], Msg("Друге", at: Noon)), "t1");
        var gate = new TaskCompletionSource<ConversationsResult<TeamChatThread>>();
        _client.OlderGate = gate;
        var cut = RenderPane(Chat);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".tc-older")));

        cut.Find(".tc-older").Click();

        cut.WaitForAssertion(() => Assert.True(cut.Find(".tc-older").HasAttribute("disabled")));
        gate.SetResult(ConversationsResult<TeamChatThread>.Success(WithOlder(Thread(Chat, 3, [], Msg("Перше", at: Noon.AddHours(-1))), "t0")));
        cut.WaitForAssertion(() => Assert.Equal(["Перше", "Друге"], Texts(cut)));
        cut.WaitForAssertion(() => Assert.False(cut.Find(".tc-older").HasAttribute("disabled")));
    }

    [Fact]
    public async Task AReadThatEndsAfterThePersonMovedToAnotherChat_AddsNothingToIt()
    {
        _client.Threads[Chat] = WithOlder(Thread(Chat, 3, [], Msg("Перший чат", at: Noon)), "t1");
        _client.Threads[OtherChat] = WithOlder(Thread(OtherChat, 2, [], Msg("Інший чат", at: Noon)), "u1");
        var gate = new TaskCompletionSource<ConversationsResult<TeamChatThread>>();
        _client.OlderGate = gate;
        var cut = RenderPane(Chat);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".tc-older")));
        cut.Find(".tc-older").Click();
        cut.WaitForAssertion(() => Assert.True(cut.Find(".tc-older").HasAttribute("disabled")));

        cut.Render(p => p
            .Add(x => x.Value, Task.FromResult(new AuthenticationState(_user)))
            .AddChildContent<TeamChatPane>(b => b.Add(x => x.ChatId, OtherChat)));
        cut.WaitForAssertion(() => Assert.Equal(["Інший чат"], Texts(cut)));
        gate.SetResult(ConversationsResult<TeamChatThread>.Success(WithOlder(Thread(Chat, 3, [], Msg("Старе з першого", at: Noon.AddHours(-1))), null, hasOlder: false)));
        // The late page is merged (or not) in a continuation posted to the renderer's dispatcher; a call queued behind it returns only once it has run, so the absence below is read AFTER the point where the page would have been added.
        await cut.InvokeAsync(() => { });

        cut.WaitForAssertion(() => Assert.False(cut.Find(".tc-older").HasAttribute("disabled")));
        Assert.Equal(["Інший чат"], Texts(cut));
        Assert.Single(cut.FindAll(".tc-older"));
    }

    private sealed class FakeTemplates : IUserTemplatesClient
    {
        public List<UserTemplateRow> Rows { get; } = [];
        public Guid? LastListedForSpace { get; private set; }
        public bool Listed { get; private set; }

        public void Reset()
        {
            LastListedForSpace = null;
            Listed = false;
        }

        public Task<ConversationsResult<IReadOnlyList<UserTemplateRow>>> ListAsync(Guid actorId, Guid? actingForSpaceId, CancellationToken cancellationToken)
        {
            Listed = true;
            LastListedForSpace = actingForSpaceId;
            return Task.FromResult(ConversationsResult<IReadOnlyList<UserTemplateRow>>.Success([.. Rows]));
        }

        public Task<ConversationsResult<Guid>> CreateAsync(Guid actorId, Guid? actingForSpaceId, string? title, string? body, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<Guid>.Success(Guid.NewGuid()));

        public Task<ConversationsResult<bool>> UpdateAsync(Guid actorId, Guid? actingForSpaceId, Guid templateId, string? title, string? body, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<bool>.Success(true));

        public Task<ConversationsResult<bool>> DeleteAsync(Guid actorId, Guid? actingForSpaceId, Guid templateId, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<bool>.Success(true));
    }
    // «@» in the field of the team chat (board ChatTeamMention, #9400 part 4b, DEC-397 item 6): the members of THIS chat above the field, narrowed by the letters after it; a pick puts the green «@Імʼя Прізвище» in
    // the text and keeps the member's id beside it; only the ids that are still in the text go with the message; the bubble paints green exactly the people chosen.
    private static readonly Guid Maria = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid Marta = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid Olena = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

    private static TeamChatThread WithMembers(params TeamChatMessage[] messages) =>
        Thread(Chat, 4, ["Олена", "Марія"], messages) with
        {
            Members =
            [
                new TeamChatMember(Actor, "Я Сам", false, null),
                new TeamChatMember(Maria, "Марія Бондар", false, null),
                new TeamChatMember(Marta, "Марта Литвин", false, "photos/marta.jpg"),
                new TeamChatMember(Olena, "Олена Коваль", true, null),
            ],
        };

    private BunitJSModuleInterop? _mentionKeys;

    // The caret is the browser's: the keys module answers it, and a test says where it is by typing — the caret follows the text typed.
    private void Type(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string text)
    {
        _mentionKeys!.Setup<int>("caret", _ => true).SetResult(text.Length);
        cut.Find("textarea.tc-field").Input(text);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderWithMembers(params TeamChatMessage[] messages)
    {
        _mentionKeys = JSInterop.SetupModule(inv => inv.Identifier == "import" && inv.Arguments.Count > 0 && inv.Arguments[0]?.ToString()?.Contains("team-mention", StringComparison.Ordinal) == true);
        _mentionKeys.SetupVoid("attach", _ => true).SetVoidResult();
        _mentionKeys.SetupVoid("setOpen", _ => true).SetVoidResult();
        _mentionKeys.SetupVoid("focusAt", _ => true).SetVoidResult();
        _client.Threads[Chat] = WithMembers(messages);
        var cut = RenderPane(Chat);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("textarea.tc-field")));
        return cut;
    }

    [Fact]
    public void AtSignAndLetters_OpenTheMembersAboveTheField_NarrowedToTheNamesThatStartWithThem_NeverTheReader()
    {
        var cut = RenderWithMembers(Msg("Привіт"));

        Type(cut, "Хто візьме суботу? @ма");

        var rows = cut.FindAll("[data-testid=mention-row]");
        Assert.Equal(["Марія Бондар", "Марта Литвин"], rows.Select(r => r.QuerySelector(".tc-mention-name")!.TextContent));
        Assert.Equal(["teacher", "teacher"], rows.Select(r => r.QuerySelector(".tc-mention-role")!.TextContent));
        Assert.Equal("true", rows[0].GetAttribute("aria-selected"));
        Assert.Equal("false", rows[1].GetAttribute("aria-selected"));
        Assert.Equal("/media/photos/marta.jpg", rows[1].QuerySelector("img.tc-mention-photo")!.GetAttribute("src"));
        Assert.Equal("Mention a member", cut.Find("[data-testid=mention-list]").GetAttribute("aria-label"));
    }

    [Fact]
    public void ABareAtSign_OffersEveryoneElse_WithTheOwnersRoleSaid_AndTheReaderIsNotOffered()
    {
        var cut = RenderWithMembers(Msg("Привіт"));

        Type(cut, "@");

        var names = cut.FindAll("[data-testid=mention-row] .tc-mention-name").Select(r => r.TextContent).ToList();
        Assert.DoesNotContain("Я Сам", names);
        Assert.Equal(3, names.Count);
        Assert.Equal("administration", cut.FindAll("[data-testid=mention-row]").Single(r => r.TextContent.Contains("Олена")).QuerySelector(".tc-mention-role")!.TextContent);
    }

    [Theory]
    [InlineData("пошта a@ма")]
    [InlineData("@ма вже вибрано і пробіл")]
    [InlineData("@zzz")]
    [InlineData("звичайний текст")]
    public void TheListIsNotOpen_WhenTheAtSignIsInsideAWord_TheWordIsOver_OrNobodyMatches(string draft)
    {
        var cut = RenderWithMembers(Msg("Привіт"));

        Type(cut, draft);

        Assert.Empty(cut.FindAll("[data-testid=mention-list]"));
    }

    [Fact]
    public void APick_PutsTheNameInTheText_ClosesTheList_AndTheSendCarriesTheMembersId()
    {
        var cut = RenderWithMembers(Msg("Привіт"));
        Type(cut, "Хто візьме суботу? @ма");

        cut.FindAll("[data-testid=mention-row]")[0].Click();

        Assert.Empty(cut.FindAll("[data-testid=mention-list]"));
        Assert.Equal("Хто візьме суботу? @Марія Бондар ", cut.Find("textarea.tc-field").GetAttribute("value"));

        cut.Find("form.tc-input").Submit();

        cut.WaitForAssertion(() => Assert.Equal([Maria], _client.LastMentions));
        Assert.Equal("Хто візьме суботу? @Марія Бондар ", _client.Sent.Last().Text);
    }

    [Fact]
    public void AMentionWhoseTextWasDeleted_IsNotSent_AndTwoPicksAreBothSent()
    {
        var cut = RenderWithMembers(Msg("Привіт"));
        Type(cut, "@ма");
        cut.FindAll("[data-testid=mention-row]")[0].Click();
        Type(cut, "@Марія Бондар @ол");
        cut.FindAll("[data-testid=mention-row]")[0].Click();

        cut.Find("form.tc-input").Submit();
        cut.WaitForAssertion(() => Assert.Equal([Maria, Olena], _client.LastMentions.Order()));

        Type(cut, "@ма");
        cut.FindAll("[data-testid=mention-row]")[0].Click();
        Type(cut, "передумав — просто текст");
        cut.Find("form.tc-input").Submit();

        cut.WaitForAssertion(() => Assert.Equal(2, _client.Sent.Count));
        Assert.Empty(_client.LastMentions);
    }

    [Fact]
    public void TheBubble_PaintsGreenExactlyTheNamesOfThePeopleChosen_NotAHandTypedAtName()
    {
        var chosen = Msg("Привіт @Марія Бондар, і ще @Марта Литвин") with { Mentions = [Maria] };
        var cut = RenderWithMembers(chosen);

        cut.WaitForAssertion(() => Assert.Equal(["@Марія Бондар"], cut.FindAll(".tc-mention").Select(m => m.TextContent)));
        Assert.Contains("@Марта Литвин", cut.Find(".tc-text").TextContent);
    }

    [Fact]
    public void AMessageWithNoMentionsIds_HasNoGreen_EvenIfTheTextHasAnAtName()
    {
        var cut = RenderWithMembers(Msg("Привіт @Марія Бондар"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".tc-text")));
        Assert.Empty(cut.FindAll(".tc-mention"));
    }
}
