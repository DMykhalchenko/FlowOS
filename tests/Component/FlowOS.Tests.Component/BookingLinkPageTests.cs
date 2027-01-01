using Bunit;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Payments;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #9046 layer 3 — BookingLink board: a guest's booking, reached by its personal link.
public sealed class BookingLinkPageTests : FlowOSTestContext
{
    private const string Token = "a-personal-token";
    private static readonly Guid SlotId = Guid.NewGuid();
    private static readonly Guid BookingId = Guid.NewGuid();

    private static EventDetailViewModel Class(DateTimeOffset start) => new(
        SlotId, "Vinyasa", start, start.AddMinutes(75), "Breath Space", Guid.NewGuid(), "Maria Bondar", null, 10, 5,
        "BookingOpen", "Light hall", 35_000, StudioSlug: "breath", CancellationWindow: TimeSpan.FromHours(2),
        StreetAddress: "12 Sahaidachnoho St");

    private IRenderedComponent<BookingLinkPage> Render(string token, FakePersonalLinkClient links, IEventDetailClient detail, string? startUri = null, bool interactive = false)
    {
        Services.AddScoped<IBookingPersonalLinkClient>(_ => links);
        Services.AddScoped(_ => detail);
        if (interactive)
            Renderer.SetRendererInfo(new Microsoft.AspNetCore.Components.RendererInfo("Server", isInteractive: true));
        if (startUri is not null)
            Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo(startUri);
        return Render<BookingLinkPage>(p => p.Add(x => x.Token, token));
    }

    private static IEventDetailClient DetailOf(EventDetailViewModel model)
    {
        var detail = Substitute.For<IEventDetailClient>();
        detail.GetAsync(SlotId, Arg.Any<CancellationToken>()).Returns(model);
        return detail;
    }

    [Fact]
    public void TheToken_DrawsTheBooking_WithTheCalendarAndTheCancelLine()
    {
        var start = new DateTimeOffset(2099, 1, 1, 10, 0, 0, TimeSpan.Zero);
        var links = new FakePersonalLinkClient(Token, new PersonalLinkBooking(BookingId, SlotId, IsCancelled: false));

        var cut = Render(Token, links, DetailOf(Class(start)));

        cut.WaitForAssertion(() => Assert.Equal("Vinyasa", cut.Find(".bkl-title").TextContent));
        Assert.Contains("Breath Space · Light hall", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("12 Sahaidachnoho St", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Maria Bondar", cut.Markup, StringComparison.Ordinal);
        Assert.EndsWith($"/book/{SlotId}/calendar.ics?b={Token}", cut.Find("a.bkl-calendar").GetAttribute("href"));
        cut.WaitForAssertion(() => Assert.StartsWith("Cancel booking · free until", cut.Find(".bcl-link").TextContent));
    }

    [Fact]
    public void ThePlaceRow_OffersTheRoute_ToTheStreetAndCity_AndTheTeacherIsNamedByRole()
    {
        var links = new FakePersonalLinkClient(Token, new PersonalLinkBooking(BookingId, SlotId, IsCancelled: false));
        var model = Class(new DateTimeOffset(2099, 1, 1, 10, 0, 0, TimeSpan.Zero)) with { AddressLocality = "Kyiv" };

        var cut = Render(Token, links, DetailOf(model));

        cut.WaitForAssertion(() => Assert.Equal(
            "https://www.google.com/maps/dir/?api=1&destination=12%20Sahaidachnoho%20St%2C%20Kyiv",
            cut.Find("a.bkl-route").GetAttribute("href")));
        Assert.Equal("teacher", cut.Find(".bkl-role").TextContent);
    }

    [Fact]
    public void AnOnlineClass_HasNoRoute()
    {
        var links = new FakePersonalLinkClient(Token, new PersonalLinkBooking(BookingId, SlotId, IsCancelled: false));
        var model = Class(new DateTimeOffset(2099, 1, 1, 10, 0, 0, TimeSpan.Zero)) with { Format = "Online" };

        var cut = Render(Token, links, DetailOf(model));

        cut.WaitForAssertion(() => Assert.Equal("Vinyasa", cut.Find(".bkl-title").TextContent));
        Assert.Empty(cut.FindAll("a.bkl-route"));
    }

    // #13979 — the parameters are set again after the circuit reconnects: the booking stays on screen while it is read again.
    [Fact]
    public void TheSameTokenSetAgain_TheBookingStaysWhileItIsRead()
    {
        var links = new FakePersonalLinkClient(Token, new PersonalLinkBooking(BookingId, SlotId, IsCancelled: false));
        var model = Class(new DateTimeOffset(2099, 1, 1, 10, 0, 0, TimeSpan.Zero));
        var detail = DetailOf(model);
        var cut = Render(Token, links, detail);
        cut.WaitForAssertion(() => Assert.Equal("Vinyasa", cut.Find(".bkl-title").TextContent));
        var read = new TaskCompletionSource<EventDetailViewModel?>();
        detail.GetAsync(SlotId, Arg.Any<CancellationToken>()).Returns(read.Task);

        cut.Render(p => p.Add(x => x.Token, Token));

        Assert.Equal("Vinyasa", cut.Find(".bkl-title").TextContent);
        read.SetResult(model with { Title = "Hatha" });
        cut.WaitForAssertion(() => Assert.Equal("Hatha", cut.Find(".bkl-title").TextContent));
    }

    // Another token is another booking; and its answer, late, is not drawn once the first token is asked again.
    [Fact]
    public void TheAnswerForATokenNoLongerAsked_IsDropped()
    {
        var links = new FakePersonalLinkClient(Token, new PersonalLinkBooking(BookingId, SlotId, IsCancelled: false));
        var model = Class(new DateTimeOffset(2099, 1, 1, 10, 0, 0, TimeSpan.Zero));
        var detail = DetailOf(model);
        var cut = Render(Token, links, detail);
        cut.WaitForAssertion(() => Assert.Equal("Vinyasa", cut.Find(".bkl-title").TextContent));

        cut.Render(p => p.Add(x => x.Token, "another-token"));
        cut.WaitForAssertion(() => Assert.DoesNotContain("Vinyasa", cut.Markup, StringComparison.Ordinal));
        var read = new TaskCompletionSource<EventDetailViewModel?>();
        detail.GetAsync(SlotId, Arg.Any<CancellationToken>()).Returns(read.Task);

        cut.Render(p => p.Add(x => x.Token, Token));

        Assert.NotEmpty(cut.FindAll("[role=status]"));
        cut.Render(p => p.Add(x => x.Token, "another-token"));
        read.SetResult(model);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[role=status]")));
        Assert.DoesNotContain("Vinyasa", cut.Markup, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(31, true)]
    [InlineData(29, false)]
    public void TheTermIsTheEndOfTheClassPlus30Days(int daysSinceTheClass, bool expired)
    {
        var start = TimeProvider.System.GetUtcNow().AddDays(-daysSinceTheClass);
        var links = new FakePersonalLinkClient(Token, new PersonalLinkBooking(BookingId, SlotId, IsCancelled: false));

        var cut = Render(Token, links, DetailOf(Class(start)));

        cut.WaitForAssertion(() => Assert.Equal(expired, cut.FindAll(".expl-form").Count > 0));
        if (expired)
        {
            Assert.Contains("30 days after the class", cut.Find(".expl-why").TextContent, StringComparison.Ordinal);
            Assert.DoesNotContain("Vinyasa", cut.Markup, StringComparison.Ordinal);
            Assert.Empty(cut.FindAll("a.bkl-calendar"));
        }
    }

    [Fact]
    public void ATokenThatNamesNothing_DrawsNotFound_AndNoBooking()
    {
        var links = new FakePersonalLinkClient(Token, new PersonalLinkBooking(BookingId, SlotId, IsCancelled: false));

        var cut = Render("some-other-token", links, DetailOf(Class(new DateTimeOffset(2099, 1, 1, 10, 0, 0, TimeSpan.Zero))));

        cut.WaitForAssertion(() => Assert.Equal("Booking not found", cut.Find(".bkl-title").TextContent));
        Assert.Empty(cut.FindAll(".bcl-link"));
        Assert.Empty(cut.FindAll("a.bkl-calendar"));
    }

    [Fact]
    public void TappingTheCancelLine_CancelsByTheToken_AndSaysSo()
    {
        var start = new DateTimeOffset(2099, 1, 1, 10, 0, 0, TimeSpan.Zero);
        var links = new FakePersonalLinkClient(Token, new PersonalLinkBooking(BookingId, SlotId, IsCancelled: false));
        var cut = Render(Token, links, DetailOf(Class(start)));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bcl-link")));

        cut.Find(".bcl-link").Click();

        cut.WaitForAssertion(() => Assert.Equal("Booking cancelled", cut.Find(".bkl-title").TextContent));
        Assert.Equal([$"{Token}:student_cancelled"], links.Cancelled);
        Assert.Empty(cut.FindAll(".bcl-link"));
    }

    [Fact]
    public void ACancelledBooking_IsToldCancelled_NotOfferedAgain()
    {
        var links = new FakePersonalLinkClient(Token, new PersonalLinkBooking(BookingId, SlotId, IsCancelled: true));

        var cut = Render(Token, links, DetailOf(Class(new DateTimeOffset(2099, 1, 1, 10, 0, 0, TimeSpan.Zero))));

        cut.WaitForAssertion(() => Assert.Equal("Booking cancelled", cut.Find(".bkl-title").TextContent));
        Assert.Empty(cut.FindAll(".bcl-link"));
    }

    // #9365 (DEC-396, boards BookingLink, BookingLinkPayFailed) — the payment row of a guest who pays by card.
    private static BookingPaymentState Owing(long kopecks) => new(BookingPayFlow.OnlineRequired, 35_000, CanPay: true, HasOutstandingDebt: true, BookingPaymentMark.AwaitingPayment, kopecks);

    private IRenderedComponent<BookingLinkPage> RenderWithPayment(BookingPaymentState? state, bool returned = false, IEventDetailClient? detail = null, string query = "")
    {
        detail ??= DetailOf(Class(new DateTimeOffset(2099, 1, 1, 10, 0, 0, TimeSpan.Zero)));
        detail.GetBookingPaymentStateAsync(SlotId, BookingId, Arg.Any<CancellationToken>()).Returns(state);
        return Render(Token, new FakePersonalLinkClient(Token, new PersonalLinkBooking(BookingId, SlotId, IsCancelled: false, ReturnedFromProvider: returned)), detail, $"/b/{Token}{query}");
    }

    [Fact]
    public void APaidBooking_SaysPaid_WithTheAmountThatWasOwed()
    {
        var paid = Owing(30_000) with { Mark = BookingPaymentMark.Paid, HasOutstandingDebt = false };

        var cut = RenderWithPayment(paid);

        cut.WaitForAssertion(() => Assert.Contains("Paid", cut.Markup, StringComparison.Ordinal));
        Assert.Contains(PublicPriceDisplay.Format(30_000), cut.Markup, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(".bkl-act"));
    }

    [Fact]
    public void ADebtAfterTheReturnFromTheProvider_SaysItDidNotGoThrough_AndOffersToTryAgain()
    {
        var cut = RenderWithPayment(Owing(30_000), returned: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bkl-act")));
        Assert.Contains("Did not go through", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("nothing was charged", cut.Markup, StringComparison.Ordinal);
        Assert.Equal("Try again", cut.Find(".bkl-act").TextContent);
    }

    [Fact]
    public void ABackQueryAnyoneTypes_DoesNotSayItDidNotGoThrough()
    {
        var cut = RenderWithPayment(Owing(30_000), returned: false, query: "?back=1");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bkl-act")));
        Assert.DoesNotContain("Did not go through", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ADebtOpenedLater_IsOwedNotFailed_AndOffersTheCard()
    {
        var cut = RenderWithPayment(Owing(30_000));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bkl-act")));
        Assert.DoesNotContain("Did not go through", cut.Markup, StringComparison.Ordinal);
        Assert.Equal("Pay by card", cut.Find(".bkl-act").TextContent);
    }

    [Fact]
    public async Task TryingAgain_OpensTheCheckoutByTheToken_AndTheKeyNamesTheOwedAmount()
    {
        var detail = DetailOf(Class(new DateTimeOffset(2099, 1, 1, 10, 0, 0, TimeSpan.Zero)));
        detail.InitiateGuestBookingPaymentAsync(Token, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new OnlineCheckoutResult(PaymentProvider.Monobank, Guid.NewGuid(), null, null, "https://pay.example/invoice"));
        var cut = RenderWithPayment(Owing(30_000), returned: true, detail);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bkl-act")));

        await cut.Find(".bkl-act").ClickAsync(new());

        var pay = cut.Find("a.bkl-cta");
        Assert.Equal("https://pay.example/invoice", pay.GetAttribute("href"));
        Assert.Contains(PublicPriceDisplay.Format(30_000), pay.TextContent, StringComparison.Ordinal);
        await detail.Received(1).InitiateGuestBookingPaymentAsync(
            Token, Arg.Any<string>(), Arg.Any<string>(),
            Arg.Is<string>(u => u.EndsWith("/b/return/return-key-1", StringComparison.Ordinal) && !u.Contains(Token, StringComparison.Ordinal)), Arg.Any<CancellationToken>());
    }

    // #12055 — a guest's discounted first class in a studio that takes payment on site: the order is 300 on a 350 class, and the
    // row read the class price. It names what the order still owes.
    [Fact]
    public void AFirstClassAtTheDiscountedPrice_PaidOnSite_NamesTheOrdersAmount_NotTheClassPrice()
    {
        var trialOnSite = new BookingPaymentState(BookingPayFlow.StudioOnly, 30_000, CanPay: true, HasOutstandingDebt: true, BookingPaymentMark.AwaitingPayment, 30_000);

        var cut = RenderWithPayment(trialOnSite);

        cut.WaitForAssertion(() => Assert.Contains("Pay on site", cut.Markup, StringComparison.Ordinal));
        Assert.Contains(PublicPriceDisplay.Format(30_000), cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain(PublicPriceDisplay.Format(35_000), cut.Markup, StringComparison.Ordinal);
    }

    // #12055 — a free first class (or a membership seat) owes nothing: no «pay on site» row with the class price under it.
    [Fact]
    public void AFreeFirstClass_HasNoPayOnSiteRow()
    {
        var nothingOwed = new BookingPaymentState(BookingPayFlow.StudioOnly, 0, CanPay: true, HasOutstandingDebt: false, BookingPaymentMark.None, 0);

        var cut = RenderWithPayment(nothingOwed);

        cut.WaitForAssertion(() => Assert.Contains("Vinyasa", cut.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("Pay on site", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain(PublicPriceDisplay.Format(35_000), cut.Markup, StringComparison.Ordinal);
    }

    // #12055 — a guest sent here straight after booking can arrive before the booking's order exists (its outbox event): the page
    // read once and showed «pay on site · 350» for a card-only first class of 300. It reads again and offers the card key at 300.
    [Fact]
    public void ArrivingBeforeTheOrderExists_WaitsForIt_AndOffersTheCardAtTheOrdersAmount()
    {
        var noOrderYet = new BookingPaymentState(BookingPayFlow.OnlineRequired, 35_000, CanPay: false, HasOutstandingDebt: false);
        var detail = DetailOf(Class(new DateTimeOffset(2099, 1, 1, 10, 0, 0, TimeSpan.Zero)));
        detail.GetBookingPaymentStateAsync(SlotId, BookingId, Arg.Any<CancellationToken>()).Returns(noOrderYet, Owing(30_000) with { PriceKopecks = 30_000 });

        var cut = Render(Token, new FakePersonalLinkClient(Token, new PersonalLinkBooking(BookingId, SlotId, IsCancelled: false)), detail, $"/b/{Token}", interactive: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".bkl-act")), TimeSpan.FromSeconds(5));
        Assert.Contains(PublicPriceDisplay.Format(30_000), cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Pay on site", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void AStudioThatTakesCashOnSite_KeepsThePayOnSiteRow_AndNoCardKey()
    {
        var cut = RenderWithPayment(Owing(30_000) with { Flow = BookingPayFlow.StudioOnly });

        cut.WaitForAssertion(() => Assert.Contains("Pay on site", cut.Markup, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll(".bkl-act"));
    }
}
