using FlowOS.Web.Components.Pages.Notifications;
using FlowOS.Web.Conversations;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace FlowOS.Tests.Component;

// D52-H1 (#9746; boards ChatSearch / DeskChatSearch / ChatSearchDark) — the pieces of a search inside a chat: what the session remembers, how a text is lit, the head that becomes a field and the row
// that counts. The panes that host them are in InboxConversationTests / TeamChatPaneSearchTests.
public sealed class ChatSearchTests : FlowOSTestContext
{
    private static ChatSearchHit Hit(int minutes) => new(Guid.NewGuid(), new DateTimeOffset(2026, 11, 7, 12, 0, 0, TimeSpan.Zero).AddMinutes(minutes));

    [Fact]
    public void ASession_StartsOnTheNewestHit_CountsFromTheOldest_AndStepsBackInTimeAndForward()
    {
        var newest = Hit(30);
        var middle = Hit(20);
        var oldest = Hit(10);
        var session = new ChatSearchSession { Query = "зал" };

        session.SetHits([newest, middle, oldest]);

        Assert.Equal(3, session.Total);
        Assert.Equal(3, session.Position);
        Assert.Equal(newest.MessageId, session.CurrentId);
        Assert.False(session.CanGoNewer);
        Assert.True(session.CanGoOlder);

        Assert.True(session.GoOlder());
        Assert.Equal(2, session.Position);
        Assert.Equal(middle.MessageId, session.CurrentId);
        Assert.True(session.GoOlder());
        Assert.Equal(1, session.Position);
        Assert.Equal(oldest.MessageId, session.CurrentId);
        Assert.False(session.GoOlder());
        Assert.Equal(1, session.Position);

        Assert.True(session.GoNewer());
        Assert.Equal(2, session.Position);
    }

    [Fact]
    public void ASession_SaysNothingFoundOnlyAfterAnAnswer_AndClearDropsTheOldHits()
    {
        var session = new ChatSearchSession { Query = "зал" };

        Assert.False(session.Answered);
        Assert.Equal(0, session.Total);
        Assert.Null(session.CurrentId);

        session.SetHits([Hit(1)]);
        Assert.True(session.Answered);
        Assert.True(session.IsHit(session.CurrentId!.Value));

        session.Clear();
        Assert.False(session.Answered);
        Assert.Equal(0, session.Total);
        Assert.False(session.GoOlder());
        Assert.False(session.GoNewer());
    }

    [Fact]
    public void TheHighlight_LightsEveryOccurrence_IgnoringCase_AndFillsTheOnesOfTheCurrentMessage()
    {
        var plain = Render<ChatSearchHighlight>(p => p.Add(x => x.Text, "Світлий зал і ЗАЛ Камерний").Add(x => x.Query, "зал"));
        var current = Render<ChatSearchHighlight>(p => p.Add(x => x.Text, "зал").Add(x => x.Query, "зал").Add(x => x.Current, true));

        var marks = plain.FindAll("mark.cs-mark");
        Assert.Equal(["зал", "ЗАЛ"], marks.Select(m => m.TextContent));
        Assert.DoesNotContain(marks, m => m.ClassList.Contains("cs-mark--current"));
        Assert.Equal("Світлий зал і ЗАЛ Камерний", string.Concat(plain.Nodes.Select(n => n.TextContent)));
        Assert.Contains("cs-mark--current", current.Find("mark").ClassList);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void TheHighlight_LightsNothing_WhenThereIsNoQuery(string? query)
    {
        var cut = Render<ChatSearchHighlight>(p => p.Add(x => x.Text, "Світлий зал").Add(x => x.Query, query));

        Assert.Empty(cut.FindAll("mark"));
        Assert.Contains("Світлий зал", cut.Markup);
    }

    [Fact]
    public void TheField_ReportsTheText_AndTheKeysStepOrEnd()
    {
        var typed = new List<string>();
        var calls = new List<string>();
        var cut = Render<ChatSearchField>(p => p
            .Add(x => x.Query, string.Empty)
            .Add(x => x.QueryChanged, EventCallback.Factory.Create<string>(this, text => typed.Add(text)))
            .Add(x => x.OnOlder, EventCallback.Factory.Create(this, () => calls.Add("older")))
            .Add(x => x.OnNewer, EventCallback.Factory.Create(this, () => calls.Add("newer")))
            .Add(x => x.OnDone, EventCallback.Factory.Create(this, () => calls.Add("done"))));
        var field = cut.Find("[data-testid=chat-search-field]");

        field.Input("зал");
        field.KeyDown(new KeyboardEventArgs { Key = "Enter" });
        field.KeyDown(new KeyboardEventArgs { Key = "Enter", ShiftKey = true });
        field.KeyDown(new KeyboardEventArgs { Key = "Escape" });
        field.KeyDown(new KeyboardEventArgs { Key = "a" });
        cut.Find("[data-testid=chat-search-done]").Click();

        Assert.Equal(["зал"], typed);
        Assert.Equal(["older", "newer", "done", "done"], calls);
    }

    [Fact]
    public void TheField_OffersTheClearKeyOnlyWhileThereIsText_AndItEmptiesTheQuery()
    {
        var typed = new List<string>();
        var empty = Render<ChatSearchField>(p => p.Add(x => x.Query, string.Empty));
        var filled = Render<ChatSearchField>(p => p
            .Add(x => x.Query, "зал")
            .Add(x => x.QueryChanged, EventCallback.Factory.Create<string>(this, text => typed.Add(text))));

        Assert.Empty(empty.FindAll("[data-testid=chat-search-clear]"));

        filled.Find("[data-testid=chat-search-clear]").Click();

        Assert.Equal([string.Empty], typed);
    }

    [Fact]
    public void TheBar_CountsFromTheOldest_NamesTheQuery_AndDisablesTheKeysThatHaveNowhereToGo()
    {
        var cut = Render<ChatSearchBar>(p => p
            .Add(x => x.Query, "зал").Add(x => x.Position, 2).Add(x => x.Total, 5).Add(x => x.Answered, true)
            .Add(x => x.CanGoOlder, true).Add(x => x.CanGoNewer, false));

        Assert.Equal("2 of 5", cut.Find("[data-testid=chat-search-count]").TextContent);
        Assert.Contains("«зал»", cut.Markup);
        Assert.Null(cut.Find("[data-testid=chat-search-older]").GetAttribute("disabled"));
        Assert.NotNull(cut.Find("[data-testid=chat-search-newer]").GetAttribute("disabled"));
        Assert.Empty(cut.FindAll("[data-testid=chat-search-none]"));
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void TheBar_SaysNothingFoundOnlyOnceTheAnswerHasArrived_AndTheKeysAreInactive(bool answered, int expectedNotices)
    {
        var cut = Render<ChatSearchBar>(p => p.Add(x => x.Query, "зал").Add(x => x.Answered, answered));

        Assert.Equal(expectedNotices, cut.FindAll("[data-testid=chat-search-none]").Count);
        Assert.Empty(cut.FindAll("[data-testid=chat-search-count]"));
        Assert.NotNull(cut.Find("[data-testid=chat-search-older]").GetAttribute("disabled"));
        Assert.NotNull(cut.Find("[data-testid=chat-search-newer]").GetAttribute("disabled"));
    }
}
