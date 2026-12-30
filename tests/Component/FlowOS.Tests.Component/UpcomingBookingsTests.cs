// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Booking;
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
    private readonly Guid _actor = Guid.NewGuid();

    public UpcomingBookingsTests()
    {
        var clock = new StoppedClock();
        Services.AddSingleton<TimeProvider>(clock);
        Services.AddSingleton(new FlowOS.Web.Scheduling.StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), clock));
        Services.AddSingleton(_bookings);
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
}
