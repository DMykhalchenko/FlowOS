using System.Globalization;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components.Pages.Notifications;
using FlowOS.Web.Conversations;
using FlowOS.Web.LiveSignals;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace FlowOS.Tests.Component;

// #7459 (A6) — the «Повідомлення» tab of «Вхідні»: a row per conversation, the dot for unread and nothing bold, who wrote for a
// space always named, no id ever printed, the three-ways empty state with no action, and a live re-read on a signal.
public sealed class InboxMessagesTabTests : FlowOSTestContext
{
    private static readonly Guid Actor = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Studio = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private readonly FakeClient _client = new();
    private readonly LiveSignalBroker _broker = new(NullLogger<LiveSignalBroker>.Instance);

    public InboxMessagesTabTests()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("platform_actor_id", Actor.ToString()), new Claim("tenant_id", Studio.ToString())], "test"));
        Services.AddSingleton<IConversationsClient>(_client);
        Services.AddSingleton<ILiveSignals>(_broker);
        Services.AddSingleton(new CircuitLiveSignals(_broker, new FixedUser(user), NullLogger<CircuitLiveSignals>.Instance));
        _user = user;
    }

    private readonly ClaimsPrincipal _user;

    private static ConversationRow Row(
        string? name = "Ірина Мороз", int unread = 0, ConversationLastMessage? last = null,
        ConversationRelation relation = ConversationRelation.None, Guid? space = null, string? spaceName = null,
        ConversationCounterpartKind kind = ConversationCounterpartKind.Person, DateTimeOffset? at = null) =>
        new(Guid.NewGuid(), kind, Guid.NewGuid(), name, relation, space, spaceName, at ?? DateTimeOffset.UtcNow, unread, false, last);

    private static ConversationLastMessage Msg(string text, bool mine = false, Guid? forSpace = null, string? author = null, bool redacted = false) =>
        new(Guid.NewGuid(), author, mine, forSpace, text, redacted, DateTimeOffset.UtcNow);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderTab(Action<ComponentParameterCollectionBuilder<InboxMessagesTab>>? configure = null) =>
        Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(x => x.Value, Task.FromResult(new AuthenticationState(_user)))
            .AddChildContent<InboxMessagesTab>(configure ?? (_ => { })));

    private static TeamChatRow Pinned(Guid? chat, int unread = 0, string? lastText = null, bool mine = false, string? author = "Олена Коваль") =>
        new(Studio, "Простір Дихання", null, chat, author, mine, lastText, false, lastText is null ? null : new DateTimeOffset(2026, 11, 3, 12, 0, 0, TimeSpan.Zero), unread);

    // #13892: the app keeps the device's culture for numbers, so on an English phone the day of a row must still be in the language of the interface.
    [Fact]
    public void TheDayOfARow_IsInTheLanguageOfTheInterface_NotOfTheDevice()
    {
        var (device, language) = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("en-US");
            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            _client.Rows = [Row("Марія Бондар", last: Msg("привіт"), at: new DateTimeOffset(2026, 3, 12, 12, 0, 0, TimeSpan.Zero))];

            var cut = RenderTab();

            cut.WaitForAssertion(() => Assert.Contains("12 бер", cut.Markup));
            Assert.DoesNotContain("Mar", cut.Markup);
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (device, language);
        }
    }

    // Board SwipeConvos (owner 03.11, D15-W6): a row swiped left shows «Прочитано» while it has something unread, and nothing otherwise; there is no archive. The key is the same action as opening the chat.
    [Fact]
    public void AnUnreadConversation_HasTheReadKey_AClearOneHasNone()
    {
        var unread = Row("Марія Бондар", unread: 2, last: Msg("привіт"));
        var clear = Row("Ірина Мороз", unread: 0, last: Msg("дякую"));
        _client.Rows = [unread, clear];

        var cut = RenderTab();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ib-row:not(.ib-row--support)").Count));
        var keys = cut.FindAll(".fsr").Select(f => f.QuerySelectorAll(".fsr-key").Select(k => k.TextContent.Trim()).ToArray()).ToArray();
        Assert.Equal(["Read"], keys[0]);
        Assert.Empty(keys[1]);
    }

    [Fact]
    public void TheReadKey_MarksThatConversationReadUpToItsLastMessage_AsTheSpaceTheReaderActsFor()
    {
        var at = new DateTimeOffset(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);
        var row = Row("Марія Бондар", unread: 2, last: Msg("привіт"), space: Studio, spaceName: "Простір Дихання", at: at);
        _client.Rows = [row];
        var cut = RenderTab();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fsr-key")));

        cut.Find(".fsr-key").Click();

        cut.WaitForAssertion(() => Assert.Equal([(Studio, row.ConversationId, at)], _client.Marked.Select(m => ((Guid?)m.Space, m.Conversation, m.UpTo))));
    }

    [Fact]
    public void ThePinnedTeamChat_HasReadAndNoSound_WhileUnreadAndNotMuted_AndOnlyReadOnceMuted()
    {
        var team = new FakeTeamChatClient { Rows = [Pinned(Guid.NewGuid(), 3, "Завтра зал на прибиранні")] };
        Services.AddSingleton<ITeamChatClient>(team);
        var settings = new FakeTeamChatSettingsClient { Level = FlowOS.Modules.Conversations.Domain.ValueObjects.TeamChatNotifyLevel.MentionsOnly };
        Services.AddSingleton<ITeamChatSettingsClient>(settings);

        var cut = RenderTab();

        cut.WaitForAssertion(() => Assert.Equal(["Read", "Mute"], cut.Find(".ib-row--team").ParentElement!.ParentElement!.QuerySelectorAll(".fsr-key").Select(k => k.TextContent.Trim())));

        cut.FindAll(".fsr-key").First(k => k.TextContent.Trim() == "Mute").Click();

        // The choice is the person's, for the team chats of all their spaces (#9455): saved as «без звуку», and the key is gone once it holds.
        cut.WaitForAssertion(() => Assert.Equal([FlowOS.Modules.Conversations.Domain.ValueObjects.TeamChatNotifyLevel.Muted], settings.Saved));
        cut.WaitForAssertion(() => Assert.Equal(["Read"], cut.Find(".ib-row--team").ParentElement!.ParentElement!.QuerySelectorAll(".fsr-key").Select(k => k.TextContent.Trim())));
    }

    [Fact]
    public void ThePinnedTeamChatReadKey_MarksTheChatRead_AndAPersonInNoTeamChatIsNeverOfferedNoSound()
    {
        var team = new FakeTeamChatClient { Rows = [Pinned(Guid.NewGuid(), 3, "x")] };
        Services.AddSingleton<ITeamChatClient>(team);
        var cut = RenderTab();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fsr-key")));

        Assert.Equal("Read", cut.Find(".fsr-key").TextContent.Trim());
        cut.Find(".fsr-key").Click();

        cut.WaitForAssertion(() => Assert.Equal(Studio, Assert.Single(team.Marked).Space));
    }

    [Fact]
    public void ATeacherOfTheSpaceTheReaderActsFor_IsToldFromAStudent_ByThePhrase()
    {
        _client.Rows = [Row("Марія Бондар", relation: ConversationRelation.LeadsInThisSpace, space: Studio, spaceName: "Простір Дихання")];

        var cut = RenderTab();

        cut.WaitForAssertion(() => Assert.Equal(" · leads in your space · Простір Дихання", cut.Find(".ib-context").TextContent));
    }

    [Fact]
    public void TheCounterShowsTheNumberOfUnreadMessages_AndTheTimeTurnsGreen()
    {
        _client.Rows = [Row(unread: 3, last: Msg("привіт"))];

        var cut = RenderTab();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("3", cut.Find(".ib-row:not(.ib-row--support) .ib-count").TextContent);
            Assert.Contains("ib-time--unread", cut.Find(".ib-row:not(.ib-row--support) .ib-time").ClassName);
        });
    }

    [Fact]
    public void ThePinnedTeamChat_SitsAboveTheConversations_WithAnAuthorOnItsLastLine_AndTheCount()
    {
        var chat = Guid.NewGuid();
        _client.Rows = [Row("Ірина Мороз")];
        Services.AddSingleton<ITeamChatClient>(new FakeTeamChatClient { Rows = [Pinned(chat, 3, "Завтра зал на прибиранні")] });

        var cut = RenderTab();

        cut.WaitForAssertion(() =>
        {
            var rows = cut.FindAll(".ib-row:not(.ib-row--support)");
            Assert.Equal(2, rows.Count);
            Assert.Contains("ib-row--team", rows[0].ClassName);
            Assert.Equal($"/me/messages/c/{chat}", rows[0].GetAttribute("href"));
            Assert.Equal("Team · Простір Дихання", rows[0].QuerySelector(".ib-name")!.TextContent);
            Assert.Equal("Олена К.: Завтра зал на прибиранні", rows[0].QuerySelector(".ib-last")!.TextContent);
            Assert.Equal("3", rows[0].QuerySelector(".ib-count")!.TextContent);
        });
    }

    // DEC-425 (D52-X28; boards InboxChatsSupport / DeskChatSupport): «Підтримка FlowOS» is the first row — a row of its own even before the first message, opening the empty thread.
    [Fact]
    public void ThePersonWithNoSupportThread_StillHasTheSupportRowFirst_OpeningTheEmptyThread_AndTheEmptyStateSitsUnderIt()
    {
        _client.Rows = [];

        var cut = RenderTab();

        cut.WaitForAssertion(() =>
        {
            var support = Assert.Single(cut.FindAll("[data-testid=inbox-support-row]"));
            Assert.Equal("/me/messages/c/new?support=1", support.GetAttribute("href"));
            Assert.Contains("FlowOS Support", support.TextContent, StringComparison.Ordinal);
            Assert.StartsWith("f", support.QuerySelector(".ib-avatar")!.TextContent, StringComparison.Ordinal);
            Assert.NotEmpty(cut.FindAll(".ib-empty"));
        });
        Assert.True(cut.Markup.IndexOf("inbox-support-row", StringComparison.Ordinal) < cut.Markup.IndexOf("ib-empty", StringComparison.Ordinal));
    }

    // Board InboxChatsWelcome (D52-X60): a new person whose only message is the founder's welcome. The welcome does not stamp the thread's LastMessageAt (it is not an exchange), so the
    // row's time is the message's own; and someone HAS written to them, so «Розмов ще немає» is not drawn under the row.
    [Fact]
    public void APersonWhoseOnlyMessageIsTheWelcome_SeesTheSupportRowWithItsTime_AndNoEmptyState()
    {
        var welcome = new ConversationLastMessage(Guid.NewGuid(), "Данило", false, null, "Вітаємо у FlowOS!", false, new DateTimeOffset(2026, 11, 3, 10, 12, 0, TimeSpan.Zero));
        _client.Rows = [Row(name: null, unread: 1, last: welcome, kind: ConversationCounterpartKind.Platform) with { LastMessageAt = null }];

        var cut = RenderTab();

        cut.WaitForAssertion(() =>
        {
            var support = cut.Find("[data-testid='inbox-support-row']");
            Assert.Contains("Вітаємо у FlowOS!", support.TextContent, StringComparison.Ordinal);
            Assert.NotEqual(string.Empty, support.QuerySelector(".ib-time")!.TextContent.Trim());
            Assert.Empty(cut.FindAll(".ib-empty"));
        });
    }

    [Fact]
    public void AnExistingSupportThread_IsThePinnedFirstRow_WithItsLastLineAndUnread_AndNotAnOrdinaryRow()
    {
        var support = Row(name: null, unread: 2, last: Msg("Знайшли: оплата дійшла", author: "Данило"), kind: ConversationCounterpartKind.Platform);
        _client.Rows = [Row("Марія Бондар", last: Msg("привіт")), support];

        var cut = RenderTab();

        cut.WaitForAssertion(() =>
        {
            var rows = cut.FindAll(".ib-row").ToList();
            Assert.Equal(2, rows.Count);
            Assert.Contains("ib-row--support", rows[0].ClassName, StringComparison.Ordinal);
            Assert.Equal($"/me/messages/c/{support.ConversationId}", rows[0].GetAttribute("href"));
            Assert.Contains("Знайшли: оплата дійшла", rows[0].TextContent, StringComparison.Ordinal);
            Assert.DoesNotContain("Данило:", rows[0].TextContent, StringComparison.Ordinal);
            Assert.Equal("2", rows[0].QuerySelector(".ib-count")!.TextContent.Trim());
            Assert.DoesNotContain("ib-row--support", rows[1].ClassName, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void ASpacesSupportThread_IsAPinnedRowToo_NamedBySpace_BesideThePersonsOwn()
    {
        var own = Row(name: null, last: Msg("своє"), kind: ConversationCounterpartKind.Platform);
        var space = Row(name: null, last: Msg("простір"), space: Studio, spaceName: "Простір Дихання", kind: ConversationCounterpartKind.Platform);
        _client.Rows = [space, own];

        var cut = RenderTab();

        cut.WaitForAssertion(() =>
        {
            var support = cut.FindAll("[data-testid=inbox-support-row]").ToList();
            Assert.Equal(2, support.Count);
            Assert.Equal($"/me/messages/c/{own.ConversationId}", support[0].GetAttribute("href"));
            Assert.Contains("Простір Дихання", support[1].TextContent, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void TheSearchPill_NarrowsTheSupportRowByItsTitleLikeAnyOther()
    {
        _client.Rows = [Row("Марія Бондар", last: Msg("привіт"))];
        var cut = RenderTab();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=inbox-support-row]")));

        cut.Find("[data-testid=inbox-search]").Input("Марія");
        Assert.Empty(cut.FindAll("[data-testid=inbox-support-row]"));

        cut.Find("[data-testid=inbox-search]").Input("support");
        Assert.NotEmpty(cut.FindAll("[data-testid=inbox-support-row]"));
    }

    [Fact]
    public void ASpaceWithNoFirstMessage_StillPinsItsChat_OnTheNewTeamAddress_AndSuppressesTheEmptyState()
    {
        _client.Rows = [];
        Services.AddSingleton<ITeamChatClient>(new FakeTeamChatClient { Rows = [Pinned(null)] });

        var cut = RenderTab();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal($"/me/messages/c/new?team={Studio}", cut.Find(".ib-row--team").GetAttribute("href"));
            Assert.Empty(cut.FindAll(".ib-empty"));
            Assert.Empty(cut.FindAll(".ib-row:not(.ib-row--support) .ib-count"));
        });
    }

    [Fact]
    public void TheOpenTeamChat_IsMarkedCurrent()
    {
        var chat = Guid.NewGuid();
        Services.AddSingleton<ITeamChatClient>(new FakeTeamChatClient { Rows = [Pinned(chat)] });

        var cut = RenderTab(p => p.Add(x => x.SelectedId, chat));

        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find(".ib-row--team").GetAttribute("aria-current")));
    }

    [Fact]
    public void ARowShowsTheNameTheLastMessageAndTheDotWhenUnread_AndNothingIsBold()
    {
        _client.Rows = [Row(unread: 2, last: Msg("Дякую! А можна на вівторок?"))];

        var cut = RenderTab();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Ірина Мороз", cut.Markup);
            Assert.Contains("Дякую! А можна на вівторок?", cut.Markup);
            Assert.Single(cut.FindAll(".ib-row:not(.ib-row--support) .ib-count"));
            Assert.Equal("Unread", cut.Find(".ib-row:not(.ib-row--support) .ib-count").GetAttribute("aria-label"));
        });
    }

    [Fact]
    public void ARowWhoseCounterpartHasAPhoto_DrawsItInsteadOfTheInitial()
    {
        _client.Rows = [Row(last: Msg("Привіт")) with { CounterpartAvatarRef = "avatars/irina.jpg" }, Row(last: Msg("Привіт"))];

        var cut = RenderTab();

        cut.WaitForAssertion(() =>
        {
            var photo = Assert.Single(cut.FindAll(".ib-photo"));
            Assert.Equal("/media/avatars/irina.jpg", photo.GetAttribute("src"));
            Assert.Equal(2, cut.FindAll(".ib-row:not(.ib-row--support) .ib-avatar").Count);
        });
    }

    // #13943 — the initials stand under the picture here, and a transparent logo let them through.
    [Theory]
    [InlineData(ConversationCounterpartKind.Space, true)]
    [InlineData(ConversationCounterpartKind.Person, false)]
    public void TheLogoOfASpace_HasTheGroundOfALogo_AndAFaceDoesNot(ConversationCounterpartKind kind, bool logo)
    {
        _client.Rows = [Row(last: Msg("Привіт"), kind: kind) with { CounterpartAvatarRef = "a.webp" }];

        var cut = RenderTab();

        cut.WaitForAssertion(() => Assert.Equal(logo, Assert.Single(cut.FindAll(".ib-photo")).ClassList.Contains("space-logo")));
    }

    [Fact]
    public void ARowWithNothingUnread_HasNoDot()
    {
        _client.Rows = [Row(unread: 0, last: Msg("Привіт"))];

        var cut = RenderTab();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".ib-row:not(.ib-row--support) .ib-count")));
        Assert.Single(cut.FindAll(".ib-row:not(.ib-row--support)"));
    }

    [Fact]
    public void YourOwnLastMessage_IsPrefixedYou()
    {
        _client.Rows = [Row(last: Msg("Чекаємо на пробну!", mine: true))];

        var cut = RenderTab();

        cut.WaitForAssertion(() => Assert.Contains("You: Чекаємо на пробну!", cut.Find(".ib-row:not(.ib-row--support) .ib-last").TextContent));
    }

    [Fact]
    public void AMessageWrittenForASpaceByAnotherPerson_NamesWhoWroteIt_Shortened()
    {
        _client.Rows = [Row(last: Msg("Нагадую про оплату", forSpace: Studio, author: "Анна Мельник"))];

        var cut = RenderTab();

        cut.WaitForAssertion(() => Assert.Contains("Анна М. writes: Нагадую про оплату", cut.Find(".ib-row:not(.ib-row--support) .ib-last").TextContent));
    }

    [Fact]
    public void ABlockedConversation_SaysSo_InsteadOfItsLastMessage()
    {
        _client.Rows = [Row(last: Msg("Привіт")) with { IsBlockedByMe = true }];

        var cut = RenderTab();

        cut.WaitForAssertion(() => Assert.Equal("blocked", cut.Find(".ib-row:not(.ib-row--support) .ib-last").TextContent));
    }

    [Fact]
    public void ARedactedMessage_SaysItWasDeleted_NotAnEmptyLine()
    {
        _client.Rows = [Row(last: Msg(string.Empty, redacted: true))];

        var cut = RenderTab();

        cut.WaitForAssertion(() => Assert.Contains("Message deleted", cut.Find(".ib-row:not(.ib-row--support) .ib-last").TextContent));
    }

    [Fact]
    public void APersonWithNoProfileName_GetsAWord_NeverAnId()
    {
        var row = Row(name: null, last: Msg("Привіт"));
        _client.Rows = [row];

        var cut = RenderTab();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("User", cut.Find(".ib-row:not(.ib-row--support) .ib-name").TextContent);
            Assert.DoesNotContain(row.CounterpartId.ToString(), cut.Markup);
            // The conversation id is the route of the link, which is what a link is; no id may be READABLE text.
            Assert.DoesNotMatch(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-", cut.Find("a.ib-row").TextContent);
        });
    }

    [Fact]
    public void TheInitialsOfANameThatStartsWithASurrogatePair_AreWholeLetters_NotHalfAPair()
    {
        _client.Rows = [Row(name: "\U0001F33F Лотос", last: Msg("Привіт"))];

        var cut = RenderTab();

        cut.WaitForAssertion(() =>
        {
            var initials = cut.Find(".ib-row:not(.ib-row--support) .ib-avatar").TextContent;
            Assert.Equal("\U0001F33F\u041B", initials);
            Assert.DoesNotContain('\uFFFD', initials);
        });
    }

    [Fact]
    public void WhileItLoads_ItShowsTheSharedSkeleton_NotABespokeOne()
    {
        var gate = new TaskCompletionSource();
        _client.Gate = gate.Task;

        var cut = RenderTab();

        Assert.NotEmpty(cut.FindAll(".flow-skeleton"));
        gate.SetResult();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".flow-skeleton")));
    }

    // Board InboxChats (#9733): the relation is part of the name's line — one element to truncate, the context inside it.
    [Fact]
    public void TheRelation_IsInsideTheNameElement_SoTheNameAndItTruncateTogether()
    {
        _client.Rows = [Row("Марія Бондар", relation: ConversationRelation.LeadsInThisSpace, last: Msg("Привіт"))];

        var cut = RenderTab();

        cut.WaitForAssertion(() => Assert.Equal("Марія Бондар · leads in your space", cut.Find(".ib-row:not(.ib-row--support) .ib-name").TextContent));
        Assert.NotNull(cut.Find(".ib-row:not(.ib-row--support) .ib-name").QuerySelector(".ib-context"));
    }

    // Boards InboxChats / DeskChatTeam (#9733, owner 2026-11-07): a person's avatar fill is one of five, by the conversation id.
    [Fact]
    public void APersonsAvatar_CarriesTheToneOfItsConversationId_AndASpacesAvatarCarriesNone()
    {
        var person = Row("Марія Бондар", last: Msg("Привіт"));
        var space = Row("Простір Дихання", last: Msg("Привіт"), kind: ConversationCounterpartKind.Space);
        _client.Rows = [person, space];

        var cut = RenderTab();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ib-row:not(.ib-row--support) .ib-avatar").Count));
        var avatars = cut.FindAll(".ib-row:not(.ib-row--support) .ib-avatar");
        Assert.Contains($"ib-avatar--tone-{ConversationAvatarTone.Of(person.ConversationId)}", avatars[0].ClassList);
        Assert.Contains("ib-avatar--space", avatars[1].ClassList);
        Assert.DoesNotContain(avatars[1].ClassList, c => c.StartsWith("ib-avatar--tone-", StringComparison.Ordinal));
    }

    [Fact]
    public void TheTone_IsStablePerId_StaysInTheFivePaletteSlots_AndUsesMoreThanOneOfThem()
    {
        var id = Guid.Parse("a1b2c3d4-0000-0000-0000-000000000001");

        Assert.Equal(ConversationAvatarTone.Of(id), ConversationAvatarTone.Of(id));

        var tones = Enumerable.Range(0, 200).Select(i => ConversationAvatarTone.Of(Guid.NewGuid())).ToArray();
        Assert.All(tones, t => Assert.InRange(t, 0, ConversationAvatarTone.Count - 1));
        Assert.Equal(ConversationAvatarTone.Count, tones.Distinct().Count());
    }

    // Board InboxChats (#9733): the «Пошук» pill narrows the list by name, case-insensitively, and says so when nobody is left.
    [Fact]
    public void TheSearch_NarrowsTheListByName_AndSaysSoWhenNobodyIsLeft()
    {
        _client.Rows = [Row("Марія Бондар", last: Msg("a")), Row("Ірина Мороз", last: Msg("b"))];
        var cut = RenderTab();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ib-row:not(.ib-row--support)").Count));

        cut.Find("[data-testid=inbox-search]").Input("мор");

        cut.WaitForAssertion(() => Assert.Equal("Ірина Мороз", Assert.Single(cut.FindAll(".ib-row:not(.ib-row--support) .ib-name")).TextContent));

        cut.Find("[data-testid=inbox-search]").Input("zzz");

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".ib-row:not(.ib-row--support)")));
        Assert.NotNull(cut.Find(".ib-no-results"));

        cut.Find("[data-testid=inbox-search]").Input("");

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ib-row:not(.ib-row--support)").Count));
    }

    [Fact]
    public void TheContextNamesTheRelationAndTheSpaceTheRowBelongsTo()
    {
        _client.Rows = [Row(relation: ConversationRelation.StudentOfThisSpace, space: Studio, spaceName: "Простір Дихання", last: Msg("Привіт"))];

        var cut = RenderTab();

        cut.WaitForAssertion(() => Assert.Equal(" · studies with you · Простір Дихання", cut.Find(".ib-context").TextContent));
    }

    [Fact]
    public void ASpaceCounterpart_GetsASquareAvatar()
    {
        _client.Rows = [Row(name: "Простір Дихання", kind: ConversationCounterpartKind.Space, last: Msg("Привіт"))];

        var cut = RenderTab();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ib-avatar--space")));
    }

    [Fact]
    public void EachRowIsALink_ToItsConversation_AndTheSelectedOneIsMarkedCurrent()
    {
        var first = Row(name: "Перша", last: Msg("a"));
        var second = Row(name: "Друга", last: Msg("b"));
        _client.Rows = [first, second];

        var cut = RenderTab(p => p.Add(x => x.SelectedId, second.ConversationId));

        cut.WaitForAssertion(() =>
        {
            var rows = cut.FindAll("a.ib-row:not(.ib-row--support)");
            Assert.Equal($"/me/messages/c/{first.ConversationId}", rows[0].GetAttribute("href"));
            Assert.Null(rows[0].GetAttribute("aria-current"));
            Assert.Equal("true", rows[1].GetAttribute("aria-current"));
        });
    }

    [Fact]
    public void WithNoConversations_ItSaysOneNeutralSentence_UnderAHeading_AndOffersNoAction()
    {
        _client.Rows = [];

        var cut = RenderTab();

        // Board InboxMsgsEmpty (owner 03.11): a heading and one sentence that is true for any reader, no list of ways in, no action.
        cut.WaitForAssertion(() =>
        {
            Assert.Equal("No conversations yet", cut.Find(".ib-empty-title").TextContent);
            Assert.Equal("A conversation will appear here when you write to someone — or someone writes to you.", cut.Find(".ib-empty-text").TextContent);
            Assert.Empty(cut.FindAll(".ib-empty li"));
            Assert.Empty(cut.FindAll("button"));
            // The one link left is «Підтримка FlowOS», always the first row (DEC-425); the empty state itself offers none.
            Assert.Empty(cut.FindAll("a:not(.ib-row--support)"));
        });
    }

    [Fact]
    public void ALoadThatFails_ShowsTheErrorStateWithRetry_AndRetryReadsAgain()
    {
        _client.Fail = true;

        var cut = RenderTab();

        cut.WaitForAssertion(() => Assert.Contains("Retry", cut.Markup, StringComparison.OrdinalIgnoreCase));

        _client.Fail = false;
        _client.Rows = [Row(last: Msg("Привіт"))];
        cut.Find("button").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ib-row:not(.ib-row--support)")));
    }

    [Fact]
    public void ItReportsHowManyConversationsAreUnread_NotHowManyMessages()
    {
        _client.Rows = [Row(unread: 5, last: Msg("a")), Row(unread: 1, last: Msg("b")), Row(unread: 0, last: Msg("c"))];
        var reported = new List<int>();

        RenderTab(p => p.Add(x => x.OnUnreadChanged, EventCallback.Factory.Create<int>(this, reported.Add)));

        Assert.Equal([2], reported);
    }

    [Fact]
    public void ThePinnedTeamChatsWithSomethingUnread_CountToo_OnceEach()
    {
        _client.Rows = [Row(unread: 5, last: Msg("a")), Row(unread: 0, last: Msg("c"))];
        Services.AddSingleton<ITeamChatClient>(new FakeTeamChatClient { Rows = [Pinned(Guid.NewGuid(), 7, "x"), Pinned(Guid.NewGuid(), 0, "y")] });
        var reported = new List<int>();

        RenderTab(p => p.Add(x => x.OnUnreadChanged, EventCallback.Factory.Create<int>(this, reported.Add)));

        Assert.Equal([2], reported);   // one conversation and one team chat, not 5 + 7 messages
    }

    [Fact]
    public void TheReaderIsAskedAboutTheirOwnSpace_ButOnlyAsACandidate()
    {
        _client.Rows = [];

        RenderTab();

        Assert.Equal(Actor, _client.LastActor);
        Assert.Equal([Studio], _client.LastSpaces);
    }

    [Fact]
    public async Task ASignalForAConversationMessage_MakesItReadAgain_AndTheNewRowAppears()
    {
        _client.Rows = [Row(name: "Перша", last: Msg("a"))];
        var cut = RenderTab();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ib-row:not(.ib-row--support)")));

        _client.Rows = [Row(name: "Нова", unread: 1, last: Msg("b")), .. _client.Rows];
        await _broker.PublishAsync(
            LiveSignalScope.ForActor(new PlatformActorId(Actor)), new LiveSignal(LiveSignalKind.ConversationMessage, Guid.NewGuid()), CancellationToken.None);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(2, cut.FindAll(".ib-row:not(.ib-row--support)").Count);
            Assert.Single(cut.FindAll(".ib-row:not(.ib-row--support) .ib-count"));
        });
    }

    // #9427 — the tenant scope is heard by anyone whose session carries that tenant, so the screen is not subscribed to it: a space's
    // messages reach an administrator through their own actor scope (ConversationMessageOnMessageSentHandler).
    // #13892 — a read nobody pressed a key for: the list the person is looking at stays, and the next one draws the news.
    [Fact]
    public async Task ASignalWhoseReadFails_KeepsTheList_AndTheNextOneDrawsTheNews()
    {
        _client.Rows = [Row("Ірина Мороз", last: Msg("привіт"))];
        var cut = RenderTab();
        cut.WaitForAssertion(() => Assert.Contains("Ірина Мороз", cut.Markup, StringComparison.Ordinal));
        var signal = new LiveSignal(LiveSignalKind.ConversationMessage, Guid.NewGuid());

        _client.Fail = true;
        await _broker.PublishAsync(LiveSignalScope.ForActor(new PlatformActorId(Actor)), signal, CancellationToken.None);
        cut.WaitForAssertion(() => Assert.Equal(2, _client.Lists));
        Assert.Contains("Ірина Мороз", cut.Markup, StringComparison.Ordinal);

        _client.Fail = false;
        _client.Rows = [Row("Марія Бондар", last: Msg("я тут"))];
        await _broker.PublishAsync(LiveSignalScope.ForActor(new PlatformActorId(Actor)), signal, CancellationToken.None);
        cut.WaitForAssertion(() => Assert.Contains("Марія Бондар", cut.Markup, StringComparison.Ordinal));
    }

    // #13892 — the app is not the server that keeps the photo: its rows bring a whole address, the web's a key.
    [Theory]
    [InlineData("faces/a.webp", "/media/faces/a.webp")]
    [InlineData("https://flowos.in.ua/media/faces/a.webp", "https://flowos.in.ua/media/faces/a.webp")]
    public void APhoto_IsReadFromItsOwnAddress(string photo, string src)
    {
        _client.Rows = [Row("Ірина Мороз", last: Msg("привіт")) with { CounterpartAvatarRef = photo }];

        var cut = RenderTab();

        cut.WaitForAssertion(() => Assert.Equal(src, cut.Find(".ib-photo").GetAttribute("src")));
    }

    [Fact]
    public async Task ASignalOnTheTenantScope_IsNotHeard()
    {
        _client.Rows = [Row(name: "Перша", last: Msg("a"))];
        var cut = RenderTab();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ib-row:not(.ib-row--support)")));

        _client.Rows = [Row(name: "Нова", last: Msg("b")), .. _client.Rows];
        await _broker.PublishAsync(
            LiveSignalScope.ForTenant(new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(Studio)),
            new LiveSignal(LiveSignalKind.ConversationMessage, Guid.NewGuid()), CancellationToken.None);
        await Task.Delay(300);

        Assert.Single(cut.FindAll(".ib-row:not(.ib-row--support)"));
    }

    private sealed class FixedUser(ClaimsPrincipal user) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(user));
    }

    private sealed class FakeClient : IConversationsClient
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

        public IReadOnlyList<ConversationRow> Rows { get; set; } = [];
        public bool Fail { get; set; }
        public Task? Gate { get; set; }
        public int Lists { get; private set; }
        public Guid? LastActor { get; private set; }
        public IReadOnlyCollection<Guid> LastSpaces { get; private set; } = [];

        public async Task<ConversationsResult<IReadOnlyList<ConversationRow>>> ListAsync(
            Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken)
        {
            Lists++;
            LastActor = actorId;
            LastSpaces = spaceIds;
            if (Gate is not null)
                await Gate;
            if (Fail)
                throw new InvalidOperationException("boom");

            return ConversationsResult<IReadOnlyList<ConversationRow>>.Success(Rows);
        }

        public Task<ConversationsResult<int>> UnreadAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<int>.Success(Rows.Count(r => r.UnreadCount > 0)));

        public Task<ConversationsResult<ConversationThread>> OpenAsync(
            Guid actorId, IReadOnlyCollection<Guid> spaceIds, Guid conversationId, string? olderThanToken, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<ConversationThread>.NotFound());

        public Task<ConversationsResult<Guid>> SendAsync(Guid actorId, Guid? actingForSpaceId, Guid conversationId, string? text, FlowOS.Web.Conversations.ConversationContextRef? context, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<Guid>.NotFound());

        public List<(Guid? Space, Guid Conversation, DateTimeOffset UpTo)> Marked { get; } = [];

        public Task<ConversationsResult<Guid>> ReportAsync(
            Guid actorId, Guid? actingForSpaceId, Guid conversationId, Guid? messageId, FlowOS.Modules.Conversations.Domain.ValueObjects.MessageReportReason reason, string? details, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<Guid>.NotFound());

        public Task<ConversationsResult<bool>> SetBlockedAsync(Guid actorId, Guid? actingForSpaceId, Guid conversationId, bool blocked, CancellationToken cancellationToken) =>
            Task.FromResult(ConversationsResult<bool>.NotFound());

        public Task<ConversationsResult<bool>> MarkReadAsync(Guid actorId, Guid? actingForSpaceId, Guid conversationId, DateTimeOffset readUpTo, CancellationToken cancellationToken)
        {
            Marked.Add((actingForSpaceId, conversationId, readUpTo));
            return Task.FromResult(ConversationsResult<bool>.Success(true));
        }
    }
}
