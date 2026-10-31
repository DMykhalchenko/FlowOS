using Bunit;
using FlowOS.Web.Booking;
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

    private IRenderedComponent<BookingLinkPage> Render(string token, FakePersonalLinkClient links, IEventDetailClient detail)
    {
        Services.AddScoped<IBookingPersonalLinkClient>(_ => links);
        Services.AddScoped(_ => detail);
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
}
