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
}
