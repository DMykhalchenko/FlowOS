// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Notifications;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #13850 (boards Inbox, DockPrimaryNotifications, EventDetailSheet) — «Події» as the app draws them: the rows by day, the detail of one, what is read and hidden, and the empty, loading and failed states.
public sealed class MyEventsTests : FlowOSTestContext
{
    // 12:00 in Kyiv, so «today» and «yesterday» are far from both midnights.
    private static readonly DateTimeOffset Now = new(2027, 1, 12, 10, 0, 0, TimeSpan.Zero);

    private sealed class StoppedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly IMyEventsClient _events = Substitute.For<IMyEventsClient>();
    private readonly Guid _actor = Guid.NewGuid();

    public MyEventsTests()
    {
        var clock = new StoppedClock();
        Services.AddSingleton<TimeProvider>(clock);
        Services.AddSingleton(new FlowOS.Web.Scheduling.StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), clock));
        Services.AddSingleton(_events);
    }

    private PlatformActorId Actor => new(_actor);

    private static MyEvent Told(string text, double hoursAgo = 1, bool read = false, string? target = null)
    {
        var id = Guid.NewGuid();
        return new MyEvent(id, MyEventKind.Notification, Now.AddHours(-hoursAgo), read, "neutral", "+", null, null, text, false, null, [], true,
            Detail: new EventDetailModel("+", text, "Event", "The whole letter", [], target, "To the class", id));
    }

    private static MyEvent Live(string title, string? href) =>
        new(Guid.NewGuid(), MyEventKind.OpenAction, Now.AddMinutes(-5), true, "offer", "₴", null, "18:00", title, false, "Pay", [], href is not null, "PaymentAwaiting", Href: href);

    private void Answer(params MyEvent[] rows) => _events.GetAsync(Actor, Arg.Any<CancellationToken>()).Returns(rows);

    private IRenderedComponent<MyEvents> Draw(Action<ComponentParameterCollectionBuilder<MyEvents>>? more = null) =>
        Render<MyEvents>(p =>
        {
            p.Add(x => x.ActorId, _actor);
            more?.Invoke(p);
        });

    [Fact]
    public void Rows_StandUnderTheirDay_WithADotOnlyOnWhatIsNew()
    {
        Answer(Told("Moved"), Told("Booked", 2, read: true), Told("Paid", 24));

        var cut = Draw();

        Assert.Equal(["Today", "Yesterday"], cut.FindAll(".mn-day-heading span:first-child").Select(e => e.TextContent));
        Assert.Equal(["Moved", "Booked", "Paid"], cut.FindAll(".mn-template").Select(e => e.TextContent));
        Assert.Equal(2, cut.FindAll(".mn-new").Count);
        Assert.Equal(["11:00 AM", "10:00 AM", "12:00 PM"], cut.FindAll(".mn-time").Select(e => e.TextContent.Replace('\u202f', ' ')));
    }

    [Fact]
    public void APress_AsksTheHostToOpenTheEvent_AndAnOpenedOneIsRead()
    {
        var row = Told("Moved");
        Answer(row);
        Guid? asked = null;
        var counted = 0;
        var cut = Draw(p => p.Add(x => x.OnSelect, id => asked = id).Add(x => x.OnNewChanged, () => counted++));

        cut.Find("button.mn-card-open").Click();
        Assert.Equal(row.Id, asked);
        Assert.Empty(cut.FindAll("[data-testid=event-detail]"));

        cut.Render(p => p.Add(x => x.Selected, row.Id));

        Assert.Contains("The whole letter", cut.Find("[data-testid=event-detail]").TextContent);
        Assert.Empty(cut.FindAll(".mn-new"));
        _events.Received(1).ReadAsync(Actor, row.Id, Arg.Any<CancellationToken>());
        Assert.Equal(1, counted);
    }

    [Fact]
    public void AnEventOpenedByALink_IsReadOnceItsListHasCome()
    {
        var row = Told("Moved");
        Answer(row);

        var cut = Draw(p => p.Add(x => x.Selected, row.Id));

        cut.Find("[data-testid=event-detail]");
        _events.Received(1).ReadAsync(Actor, row.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheMainKeyOfADetail_LeadsWhereTheEventSays()
    {
        var row = Told("Moved", target: "/me/event/1");
        Answer(row);
        string? led = null;
        var cut = Draw(p => p.Add(x => x.Selected, row.Id).Add(x => x.OnTarget, href => led = href));

        var key = Services.GetRequiredService<ShellDockState>().Current!.Keys!.Single(k => k.Kind == DockKeyKind.Primary);
        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());

        Assert.Equal("To the class", key.Label);
        Assert.Equal("/me/event/1", led);
    }

    [Fact]
    public void ALiveAction_LeadsToItsPage_AndOneWithNothingToOpenIsNotAControl()
    {
        Answer(Live("Yoga", "/me/notifications"), Live("Pilates", null));
        string? led = null;
        var cut = Draw(p => p.Add(x => x.OnTarget, href => led = href));

        Assert.Single(cut.FindAll(".mn-row--static"));
        Assert.Equal(["Pay", "Pay"], cut.FindAll(".mn-pill").Select(e => e.TextContent));
        Assert.Single(cut.FindAll("button.mn-row-open")).Click();

        Assert.Equal("/me/notifications", led);
    }

    [Fact]
    public void ReadAll_LeavesTheRowsAndTakesTheDots_AndTheKeyIsPaleWithNothingNew()
    {
        Answer(Told("Moved"), Told("Paid"));
        var cut = Draw();

        cut.Find("button.me-all").Click();

        _events.Received(1).ReadAllAsync(Actor, Arg.Any<CancellationToken>());
        Assert.Equal(2, cut.FindAll(".mn-card").Count);
        Assert.Empty(cut.FindAll(".mn-new"));
        Assert.True(cut.Find("button.me-all").HasAttribute("disabled"));
    }

    [Fact]
    public void AChangeTheServerDidNotTake_IsSaid_AndTheListSaysWhatIsTrue()
    {
        Answer(Told("Moved"));
        _events.ReadAllAsync(Actor, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("offline"));
        var cut = Draw();

        cut.Find("button.me-all").Click();

        Assert.Single(cut.FindAll(".mn-new"));
        Assert.False(cut.Find("button.me-all").HasAttribute("disabled"));
        Assert.False(string.IsNullOrEmpty(Services.GetRequiredService<ShellNotices>().Announcement));
    }

    [Fact]
    public async Task Hiding_TakesTheRowAtOnce_AndTheCommandWaitsForTheToast()
    {
        var row = Told("Moved");
        Answer(row, Told("Paid"));
        var cut = Draw();
        var notices = Services.GetRequiredService<ShellNotices>();

        await cut.InvokeAsync(() => cut.FindComponent<EventDays>().Instance.OnHide.InvokeAsync(row));
        Assert.Equal(["Paid"], cut.FindAll(".mn-template").Select(e => e.TextContent));
        await _events.DidNotReceive().HideAsync(Actor, row.Id, Arg.Any<CancellationToken>());

        await cut.InvokeAsync(() => notices.Toast!.Undo!());
        notices.DismissToast(commit: false);
        Assert.Equal(2, cut.FindAll(".mn-template").Count);

        await cut.InvokeAsync(() => cut.FindComponent<EventDays>().Instance.OnHide.InvokeAsync(row));
        await notices.Toast!.Commit!();
        await _events.Received(1).HideAsync(Actor, row.Id, Arg.Any<CancellationToken>());
        Assert.Equal(["Paid"], cut.FindAll(".mn-template").Select(e => e.TextContent));
    }

    [Fact]
    public async Task AHideSentAfterTheScreenWasLeft_StillTellsTheHostToCount()
    {
        var row = Told("Moved");
        Answer(row);
        var counted = 0;
        var cut = Draw(p => p.Add(x => x.OnNewChanged, () => counted++));
        await cut.InvokeAsync(() => cut.FindComponent<EventDays>().Instance.OnHide.InvokeAsync(row));
        var commit = Services.GetRequiredService<ShellNotices>().Toast!.Commit!;

        await DisposeComponentsAsync();
        Assert.Equal(0, counted);
        await commit();

        await _events.Received(1).HideAsync(Actor, row.Id, Arg.Any<CancellationToken>());
        Assert.Equal(1, counted);
    }

    [Fact]
    public async Task AHideThatFailed_GivesTheRowBack()
    {
        var row = Told("Moved");
        Answer(row);
        _events.HideAsync(Actor, row.Id, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("offline"));
        var cut = Draw();

        await cut.InvokeAsync(() => cut.FindComponent<EventDays>().Instance.OnHide.InvokeAsync(row));
        await Services.GetRequiredService<ShellNotices>().Toast!.Commit!();

        Assert.Single(cut.FindAll(".mn-template"));
    }

    [Fact]
    public void Nothing_SaysSo()
    {
        Answer();
        var cut = Draw();
        Assert.Contains("No notifications yet", cut.Markup);
        Assert.Empty(cut.FindAll(".mn-day"));
    }

    [Fact]
    public void WhileItIsRead_TheListIsASkeleton()
    {
        _events.GetAsync(Actor, Arg.Any<CancellationToken>()).Returns(new TaskCompletionSource<IReadOnlyList<MyEvent>>().Task);
        Draw().Find(".me-load[aria-busy=true]");
    }

    [Fact]
    public async Task AFailedRead_OffersARetry_ButAListOnScreenStays()
    {
        _events.GetAsync(Actor, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("offline"));
        var cut = Draw();
        Answer(Told("Moved"));
        cut.FindAll("button").Single(b => b.TextContent.Contains("Retry", StringComparison.Ordinal)).Click();
        Assert.Single(cut.FindAll(".mn-template"));

        _events.GetAsync(Actor, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("offline"));
        await cut.Instance.ReloadAsync();
        Assert.Single(cut.FindAll(".mn-template"));
    }

    [Fact]
    public void AFailureTheHostAnswers_DrawsNoError()
    {
        _events.GetAsync(Actor, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("ended"));
        Exception? seen = null;
        var cut = Draw(p => p.Add(x => x.OnFailure, e =>
        {
            seen = e;
            return true;
        }));

        Assert.NotNull(seen);
        Assert.Empty(cut.FindAll("button:not(.me-all)"));
    }
}
