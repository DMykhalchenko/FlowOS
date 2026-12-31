// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Booking;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #13817 (boards ActualStudent, ActualEmpty) — the app's first screen: the person's own upcoming classes under day headers, with what is owed, and its empty, loading and failed states.
public sealed class UpcomingBookingsTests : FlowOSTestContext
{
    // 12:00 in Kyiv, so «today» and «tomorrow» are far from both midnights.
    private static readonly DateTimeOffset Now = new(2027, 1, 12, 10, 0, 0, TimeSpan.Zero);

    private sealed class StoppedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly IStudentBookingClient _bookings = Substitute.For<IStudentBookingClient>();
    private readonly FlowOS.Web.Notifications.IMyActionsClient _actions = Substitute.For<FlowOS.Web.Notifications.IMyActionsClient>();
    private readonly Guid _actor = Guid.NewGuid();

    public UpcomingBookingsTests()
    {
        var clock = new StoppedClock();
        Services.AddSingleton<TimeProvider>(clock);
        Services.AddSingleton(new FlowOS.Web.Scheduling.StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), clock));
        Services.AddSingleton(_bookings);
        Services.AddSingleton(_actions);
        _actions.GetAsync(default, default).ReturnsForAnyArgs([]);
    }

    private static EnrichedBookingDto Booking(string title, double hours, string status = "Confirmed", string studio = "Простір Дихання", BookingPaymentFacts? payment = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), studio, Guid.NewGuid(), title, Now.AddHours(hours), Now.AddHours(hours + 1), status, null, null, null, "Марія Бондар", Payment: payment);

    private void Answer(params EnrichedBookingDto[] rows) =>
        _bookings.GetUpcomingBookingsAsync(new PlatformActorId(_actor), Arg.Any<CancellationToken>()).Returns(rows);

    private IRenderedComponent<UpcomingBookings> Draw(Func<Exception, bool>? onFailure = null) =>
        Render<UpcomingBookings>(p => p.Add(x => x.ActorId, _actor).Add(x => x.OnFailure, onFailure));

    [Fact]
    public void Rows_StandUnderTheirDay_InTheOrderOfTheClock()
    {
        Answer(Booking("Tomorrow class", 26), Booking("Evening class", 6), Booking("Noon class", 2));

        var cut = Draw();

        Assert.Equal(["Today", "Tomorrow"], cut.FindAll(".fd-day-word").Select(e => e.TextContent.Trim()));
        var text = cut.Find("[data-testid=upcoming-list]").TextContent;
        Assert.True(text.IndexOf("Noon class", StringComparison.Ordinal) < text.IndexOf("Evening class", StringComparison.Ordinal));
        Assert.True(text.IndexOf("Evening class", StringComparison.Ordinal) < text.IndexOf("Tomorrow class", StringComparison.Ordinal));
    }

    [Fact]
    public void ARow_OpensItsClass_OnlyWhenTheHostTakesIt()
    {
        var row = Booking("Noon class", 2);
        Answer(row);
        Assert.Empty(Draw().FindAll("[role=button], button"));

        var opened = Guid.Empty;
        var cut = Render<UpcomingBookings>(p => p.Add(x => x.ActorId, _actor).Add(x => x.OnOpen, slot => opened = slot));
        cut.Find("[role=button], button").Click();

        Assert.Equal(row.SlotId, opened);
    }

    [Fact]
    public async Task ReadAgain_TheListLosesABookingThatIsGone()
    {
        Answer(Booking("Noon class", 2));
        var cut = Draw();
        Answer();

        await cut.Instance.ReloadAsync();

        cut.Find("[data-testid=upcoming-empty]");
    }

    // A single day keeps its header: the row says the hour only, so without it nothing would say which day the class is on.
    [Fact]
    public void ASingleDay_IsNamedToo()
    {
        Answer(Booking("Only class", 26));

        Assert.Equal("Tomorrow", Draw().Find(".fd-day-word").TextContent.Trim());
    }

    [Fact]
    public void AnUnpaidBooking_SaysByWhenAndHowMuch_AndAPaidOneDoesNot()
    {
        Answer(
            Booking("Owed", 6, payment: new BookingPaymentFacts(BookingPaymentMark.AwaitingPayment, 35000, Now.AddHours(4))),
            Booking("Settled", 7, payment: new BookingPaymentFacts(BookingPaymentMark.Paid)));

        var cut = Draw();

        var alert = Assert.Single(cut.FindAll(".cr-al"));
        Assert.Contains("16:00", alert.TextContent);
        Assert.Contains("350", alert.TextContent);
    }

    [Fact]
    public void MoneyHandedOverAtThePlace_IsANoteAndNotAnAlert()
    {
        Answer(Booking("At the place", 6, payment: new BookingPaymentFacts(BookingPaymentMark.AwaitingPayment, 35000, OnSiteOnly: true)));

        var cut = Draw();

        Assert.Empty(cut.FindAll(".cr-al"));
        Assert.Contains("350", cut.Find("[data-testid=upcoming-list]").TextContent);
    }

    [Fact]
    public void OnlyConfirmedBookings_AreClassesThePersonIsGoingTo()
    {
        Answer(Booking("Going", 6), Booking("Asked", 7, status: "Requested"), Booking("Left", 8, status: "Cancelled"));

        var text = Draw().Markup;

        Assert.Contains("Going", text);
        Assert.DoesNotContain("Asked", text);
        Assert.DoesNotContain("Left", text);
    }

    // DEC-370: the studio is named only where the list mixes studios.
    [Theory]
    [InlineData("Простір Дихання", false)]
    [InlineData("Інший простір", true)]
    public void TheStudio_IsNamedOnlyInAMixedList(string second, bool named)
    {
        Answer(Booking("One", 6), Booking("Two", 7, studio: second));

        Assert.Equal(named, Draw().Markup.Contains("Простір Дихання"));
    }

    [Fact]
    public void NothingAhead_IsTheEmptyState()
    {
        Answer();

        var cut = Draw();

        Assert.Equal("Nothing here yet", cut.Find("[data-testid=upcoming-empty] h2").TextContent);
        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    [Fact]
    public void WhileReading_ASkeletonStands_ThenTheRows()
    {
        var answer = new TaskCompletionSource<IReadOnlyList<EnrichedBookingDto>>();
        _bookings.GetUpcomingBookingsAsync(new PlatformActorId(_actor), Arg.Any<CancellationToken>()).Returns(answer.Task);

        var cut = Draw();
        Assert.Single(cut.FindAll(".flow-skeleton"));

        answer.SetResult([Booking("Arrived", 6)]);
        cut.WaitForAssertion(() => Assert.Contains("Arrived", cut.Markup));
        Assert.Empty(cut.FindAll(".flow-skeleton"));
    }

    [Fact]
    public void AFailedRead_OffersARetry_ThatReadsAgain()
    {
        _bookings.GetUpcomingBookingsAsync(new PlatformActorId(_actor), Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("no network"));
        var cut = Draw();
        Assert.Single(cut.FindAll("[role=alert]"));

        Answer(Booking("Back again", 6));
        cut.Find(".fer-retry").Click();

        cut.WaitForAssertion(() => Assert.Contains("Back again", cut.Markup));
        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    [Fact]
    public void AFailureTheHostAnswers_DrawsNoError()
    {
        _bookings.GetUpcomingBookingsAsync(new PlatformActorId(_actor), Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("signed out"));
        Exception? seen = null;

        var cut = Draw(e => { seen = e; return true; });

        Assert.Equal("signed out", seen?.Message);
        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    private static readonly NextClass Offer = new(Guid.NewGuid(), "Evening flow", Now.AddDays(2), null, "Марія Бондар", Guid.NewGuid(), Now.AddDays(-1));

    private INextClassClient Offers(NextClass? offer)
    {
        var next = Substitute.For<INextClassClient>();
        next.GetAsync(new PlatformActorId(_actor), Arg.Any<CancellationToken>()).Returns(offer);
        Services.AddSingleton(next);
        return next;
    }

    private IRenderedComponent<UpcomingBookings> DrawOpening(Action<Guid> open) => Render<UpcomingBookings>(p => p.Add(x => x.ActorId, _actor).Add(x => x.OnOpen, open));

    // #13836 (board ActualNext)
    [Fact]
    public void WithNothingAhead_TheNextClassIsOffered_InsteadOfTheEmptyPhrase_AndOpens()
    {
        Offers(Offer);
        Answer();
        var opened = Guid.Empty;

        var cut = DrawOpening(slot => opened = slot);

        var next = cut.Find("[data-testid=next-class]").TextContent;
        Assert.Contains("12:00", next);
        Assert.Contains("Evening flow", next);
        Assert.Contains("Марія Б.", next);
        Assert.Empty(cut.FindAll("[data-testid=upcoming-empty]"));
        cut.Find(".next-book").Click();
        Assert.Equal(Offer.SlotId, opened);
    }

    [Theory]
    [InlineData("Confirmed", false)]
    [InlineData("Cancelled", true)]
    public void AClassAhead_LeavesNoOffer_ACancelledOneDoes(string status, bool offered)
    {
        Offers(Offer);
        Answer(Booking("Mine", 6, status));

        Assert.Equal(offered, DrawOpening(_ => { }).FindAll("[data-testid=next-class]").Count == 1);
    }

    [Fact]
    public async Task AHiddenOffer_IsKeptHidden_AndTheEmptyPhraseReturns()
    {
        var next = Offers(Offer);
        Answer();
        var cut = DrawOpening(_ => { });

        cut.Find(".next-hide").Click();

        Assert.Empty(cut.FindAll("[data-testid=next-class]"));
        cut.Find("[data-testid=upcoming-empty]");
        await next.Received(1).HideAsync(new PlatformActorId(_actor), Offer.AfterSlotId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void AnOfferThatCannotBeRead_LeavesTheListAsItIs()
    {
        var next = Offers(null);
        next.GetAsync(new PlatformActorId(_actor), Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("no network"));
        Answer();

        var cut = DrawOpening(_ => { });

        cut.Find("[data-testid=upcoming-empty]");
        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    // #13856 (boards ActualStudent, ActualDone) — «Потребує дії» above the classes.
    private readonly List<string> _pages = [];
    private readonly List<Guid> _classes = [];

    private IRenderedComponent<UpcomingBookings> DrawWithActions(Func<Exception, bool>? onFailure = null) => Render<UpcomingBookings>(p => p
        .Add(x => x.ActorId, _actor).Add(x => x.OnFailure, onFailure).Add(x => x.OnOpen, slot => _classes.Add(slot)).Add(x => x.OnWeb, page => _pages.Add(page)));

    private static FlowOS.Web.Notifications.MyAction Waits(string name, Guid? slot = null, string? href = null) =>
        new(FlowOS.Web.Notifications.MyActionKind.Item, "neutral", "₴", null, "10:00", name, "350 ₴", Opens: slot is not null || href is not null, ClassId: slot, Href: href);

    [Fact]
    public void WhatWaits_StandsAboveTheClasses_WithItsCount()
    {
        Answer(Booking("Noon class", 2));
        _actions.GetAsync(new PlatformActorId(_actor), Arg.Any<CancellationToken>()).Returns([Waits("Mat Pilates", Guid.NewGuid()), Waits("Invitation", href: "/me/feed")]);

        var cut = DrawWithActions();

        Assert.Equal("2", cut.Find(".na-count").TextContent);
        Assert.True(cut.Markup.IndexOf("Mat Pilates", StringComparison.Ordinal) < cut.Markup.IndexOf("Noon class", StringComparison.Ordinal));
    }

    // #13864 — the question is drawn by a host that takes it, and is a page of the web for one that does not.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HowItWent_OpensHere_OnlyForAHostThatDrawsIt(bool drawsIt)
    {
        var finished = Guid.NewGuid();
        var asked = new List<Guid>();
        Answer();
        _actions.GetAsync(default, default).ReturnsForAnyArgs([Waits("Mat Pilates", href: $"/me/close/{finished}") with { ReflectOn = finished }]);
        var cut = Render<UpcomingBookings>(p =>
        {
            p.Add(x => x.ActorId, _actor).Add(x => x.OnWeb, page => _pages.Add(page));
            if (drawsIt)
                p.Add(x => x.OnReflect, asked.Add);
        });

        cut.Find("button.na-row").Click();

        Assert.Equal(drawsIt ? [finished] : [], asked);
        Assert.Equal(drawsIt ? [] : [$"/me/close/{finished}"], _pages);
    }

    [Fact]
    public void ARowOfAClass_OpensItHere_AndAnyOtherOpensThePageOfTheWeb()
    {
        var slot = Guid.NewGuid();
        Answer();
        _actions.GetAsync(default, default).ReturnsForAnyArgs([Waits("Mat Pilates", slot), Waits("Invitation", href: "/me/feed"), Waits("Said only")]);
        var cut = DrawWithActions();

        Assert.Equal(2, cut.FindAll("button.na-row").Count);
        // Found again for each press: a press draws the list anew.
        cut.FindAll("button.na-row")[0].Click();
        cut.FindAll("button.na-row")[1].Click();

        Assert.Equal([slot], _classes);
        Assert.Equal(["/me/feed"], _pages);
        Assert.Single(cut.FindAll(".na-row--static"));
    }

    [Fact]
    public void NothingWaits_IsSaidInOneRow()
    {
        Answer(Booking("Noon class", 2));

        Assert.Single(DrawWithActions().FindAll(".na-empty"));
    }

    // Board ActualEmpty: the phrase says itself that nothing needs an action.
    [Fact]
    public void WithNoClassesAndNothingWaiting_ThePhraseStandsAlone()
    {
        Answer();

        var cut = DrawWithActions();

        Assert.Single(cut.FindAll("[data-testid=upcoming-empty]"));
        Assert.Empty(cut.FindAll("[data-testid=needs-action]"));
    }

    [Fact]
    public void WithNoClassesAndARowThatWaits_ThePhraseIsNotSaid()
    {
        Answer();
        _actions.GetAsync(default, default).ReturnsForAnyArgs([Waits("Profile", href: "/settings")]);

        var cut = DrawWithActions();

        Assert.Single(cut.FindAll(".na-row"));
        Assert.Empty(cut.FindAll("[data-testid=upcoming-empty]"));
    }

    [Fact]
    public async Task WhatWaits_IsReadAgainAlone_AndAFailedReadKeepsTheRows()
    {
        Answer(Booking("Noon class", 2));
        var cut = DrawWithActions();
        _actions.GetAsync(default, default).ReturnsForAnyArgs([Waits("How was it", href: "/me/close/1")]);

        await cut.Instance.ReloadActionsAsync();
        _actions.GetAsync(default, default).ThrowsAsyncForAnyArgs(new InvalidOperationException("read failed"));
        await cut.Instance.ReloadActionsAsync();

        Assert.Contains("How was it", cut.Markup, StringComparison.Ordinal);
        await _bookings.ReceivedWithAnyArgs(1).GetUpcomingBookingsAsync(default, default);
    }

    [Fact]
    public void NothingWaits_IsNotSaidBesideTheClassToComeBackTo()
    {
        Answer();
        var next = Substitute.For<INextClassClient>();
        next.GetAsync(default, default).ReturnsForAnyArgs(new NextClass(Guid.NewGuid(), "Next class", Now.AddDays(3), null, "Марія Бондар", Guid.NewGuid(), Now.AddDays(-1)));
        Services.AddSingleton(next);

        var cut = DrawWithActions();

        Assert.Contains("Next class", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("[data-testid=needs-action]"));
    }

    [Fact]
    public void ActionsThatCannotBeRead_LeaveTheClasses()
    {
        Answer(Booking("Noon class", 2));
        _actions.GetAsync(default, default).ThrowsAsyncForAnyArgs(new InvalidOperationException("read failed"));

        var cut = DrawWithActions();

        Assert.Contains("Noon class", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("[data-testid=needs-action]"));
    }

    [Fact]
    public async Task ReadAgain_WhatIsDoneLeavesTheBlock()
    {
        Answer(Booking("Noon class", 2));
        _actions.GetAsync(default, default).ReturnsForAnyArgs([Waits("Mat Pilates", Guid.NewGuid())]);
        var cut = DrawWithActions();
        _actions.GetAsync(default, default).ReturnsForAnyArgs([]);

        await cut.Instance.ReloadAsync();

        Assert.DoesNotContain("Mat Pilates", cut.Markup, StringComparison.Ordinal);
        Assert.Single(cut.FindAll(".na-empty"));
    }

    // A host that cannot open a page of the web is not asked what waits.
    [Fact]
    public void WithoutAWeb_TheActionsAreNotRead()
    {
        Answer(Booking("Noon class", 2));

        Draw();

        _actions.DidNotReceiveWithAnyArgs().GetAsync(default, default);
    }

    private (IRenderedComponent<UpcomingBookings> Cut, ShellActionsState Dock) DrawFor(FlowOS.Web.Shell.PersonFacts? person)
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.ShellDockPrimaryAction));
        var cut = Render<UpcomingBookings>(p => p.Add(x => x.ActorId, _actor).Add(x => x.Person, person));
        return (cut, Services.GetRequiredService<ShellActionsState>());
    }

    private static string? Primary(ShellActionsState dock) => dock.Current?.Actions.FirstOrDefault(a => a.IsPrimary)?.Href;

    // #13957, board DockPrimaryActual: a student finds a class from the dock and leaves a request from the title line.
    [Fact]
    public void AStudent_HasFindInTheDock_AndTheRequestInTheTitleLine()
    {
        Answer(Booking("Noon class", 2));

        var (cut, dock) = DrawFor(new("Марія", "М", LeavesRequests: true));

        Assert.Equal("/practitioners", Primary(dock));
        Assert.Equal("/me/requests?new=1", cut.FindAll(".fhc-text").Single().GetAttribute("href"));
        Assert.Empty(cut.FindAll(".ub-none-key"));
    }

    // Board DockPrimaryActualEmpty: the same request is the key of the empty state, and the title line has none.
    [Fact]
    public void WithNothingAhead_TheRequestIsTheKeyOfTheEmptyState()
    {
        Answer();

        var (cut, dock) = DrawFor(new("Марія", "М", LeavesRequests: true));

        Assert.Equal("/practitioners", Primary(dock));
        Assert.Equal("/me/requests?new=1", cut.Find("[data-testid=upcoming-empty] .ub-none-key").GetAttribute("href"));
        Assert.Empty(cut.FindAll(".fhc-text"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhileTheServerTakesNoRequests_NoKeyOffersOne(bool booked)
    {
        Answer(booked ? [Booking("Noon class", 2)] : []);

        var (cut, dock) = DrawFor(new("Марія", "М"));

        Assert.Equal("/practitioners", Primary(dock));
        Assert.DoesNotContain("/me/requests", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain(dock.Current!.Actions, a => a.Href!.StartsWith("/me/requests", StringComparison.Ordinal));
    }

    [Fact]
    public void WhoCreatesClasses_HasANewClassInTheDock_AndFindInTheTitleLine()
    {
        Answer(Booking("Noon class", 2));

        var (cut, dock) = DrawFor(new("Марія", "М", Teaches: true, CreatesClasses: true));

        Assert.Equal("/admin/schedule/new", Primary(dock));
        Assert.Equal("/practitioners", cut.FindAll(".fhc-text").Single().GetAttribute("href"));
    }

    [Fact]
    public async Task UntilThePersonIsKnown_NoKeyIsDrawn_AndTheDockIsLeftWithTheScreen()
    {
        Answer(Booking("Noon class", 2));
        var (cut, dock) = DrawFor(null);
        Assert.Null(dock.Current);

        cut.Render(p => p.Add(x => x.Person, new FlowOS.Web.Shell.PersonFacts("Марія", "М")));
        Assert.Equal("/practitioners", Primary(dock));

        await DisposeComponentsAsync();
        Assert.Null(dock.Current);
    }
}
