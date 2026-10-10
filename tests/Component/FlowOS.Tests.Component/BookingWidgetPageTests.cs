// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Web.Components.Pages.Embed;
using FlowOS.Web.Embed;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FlowOS.Tests.Component;

// #7250 — the booking widget's framed page against its spec (docs/ui/pages/embed/s/[Slug]/spec.md):
// a step is shown only when it offers a real choice, the studio decides which step comes first, the day
// strip opens on the first day that has a class, the chosen class is handed to the full booking page by
// a real link, and no internal id of a teacher reaches the markup. Assertions key on the invariant
// (English) resx values, as the peer public-page tests do.
public sealed class BookingWidgetPageTests : FlowOSTestContext
{
    private static readonly Guid Olena = Guid.NewGuid();
    private static readonly Guid Marko = Guid.NewGuid();
    private readonly IBookingWidgetClient _client = Substitute.For<IBookingWidgetClient>();

    public BookingWidgetPageTests()
    {
        Services.AddSingleton(_client);
        Services.AddScoped<EmbedCircuitCulture>();
    }

    // Days are counted from the studio's own "today", which is what the page's day strip starts on.
    private BookingWidgetClass Class(
        string title, int day, int hour, Guid? teacher = null, string? teacherName = null,
        string? discipline = "yoga", long? price = 35000, int booked = 2, int capacity = 12)
    {
        var studioTime = Services.GetRequiredService<FlowOS.Web.Scheduling.StudioTime>();
        var start = studioTime.FromWallClock(studioTime.Today.AddDays(day).AddHours(hour));
        return new BookingWidgetClass(Guid.NewGuid(), title, start, start.AddHours(1), capacity, booked, price,
            teacher, teacherName, null, discipline, Online: false, Individual: false);
    }

    private IRenderedComponent<BookingWidgetPage> RenderPage(
        WidgetFirstStep firstStep, string colour = "#495e30", string ink = WidgetColour.LightInk, params BookingWidgetClass[] classes)
    {
        _client.GetAsync("sintez", Arg.Any<CancellationToken>())
            .Returns(new BookingWidgetView("sintez", "Sintez", colour, ink, firstStep, classes));
        var cut = Render<BookingWidgetPage>(p => p.Add(c => c.Slug, "sintez"));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".bw-skeleton")));
        return cut;
    }

    private static string Title(IRenderedComponent<BookingWidgetPage> cut) => cut.Find("#bw-title").TextContent.Trim();

    private static List<string> Rows(IRenderedComponent<BookingWidgetPage> cut) =>
        [.. cut.FindAll(".bw-row .bw-row-name").Select(e => e.TextContent.Trim())];

    [Fact]
    public void NoWidget_IsTheOneUnavailableState()
    {
        _client.GetAsync("sintez", Arg.Any<CancellationToken>()).Returns((BookingWidgetView?)null);

        var cut = Render<BookingWidgetPage>(p => p.Add(c => c.Slug, "sintez"));

        cut.WaitForAssertion(() => Assert.Contains("Service temporarily unavailable", cut.Markup));
        Assert.Empty(cut.FindAll(".bw-row, .bw-class, .bw-confirm"));
    }

    [Fact]
    public void AFailedRead_IsTheSameUnavailableState()
    {
        _client.GetAsync("sintez", Arg.Any<CancellationToken>()).ThrowsAsync(new TimeoutException());

        var cut = Render<BookingWidgetPage>(p => p.Add(c => c.Slug, "sintez"));

        cut.WaitForAssertion(() => Assert.Contains("Service temporarily unavailable", cut.Markup));
    }

    [Fact]
    public void AStudioWithNoOpenClass_SaysSo_AndOffersNothingToPick()
    {
        var cut = RenderPage(WidgetFirstStep.Discipline);

        Assert.Contains("No open classes in the next two weeks.", cut.Markup);
        Assert.Empty(cut.FindAll(".bw-row, .bw-day"));
    }

    [Fact]
    public void OneDisciplineAndOneTeacher_SkipsBothSteps_AndOpensOnTheClasses()
    {
        var cut = RenderPage(WidgetFirstStep.Discipline, classes: Class("Hatha", 1, 9, Olena, "Olena"));

        Assert.Equal("Classes", Title(cut));
        Assert.Single(cut.FindAll(".bw-class"));
        // Nothing to go back to: both steps were skipped.
        Assert.Empty(cut.FindAll("button.bw-back"));
    }

    [Fact]
    public void DisciplineFirst_ThenOnlyTheTeachersOfThatDiscipline()
    {
        var cut = RenderPage(WidgetFirstStep.Discipline, classes:
        [
            Class("Hatha", 1, 9, Olena, "Olena", "yoga"),
            Class("Yin", 2, 18, Marko, "Marko", "yoga"),
            Class("Stretch", 1, 19, Marko, "Marko", "stretching"),
        ]);

        Assert.Equal("Discipline", Title(cut));
        Assert.Equal("All classes", Rows(cut)[0]);
        Assert.Equal(3, Rows(cut).Count);

        // «stretching» has one teacher only, so the teacher step is skipped for it.
        cut.FindAll(".bw-row").Single(r => r.TextContent.Contains("1 class")).Click();
        Assert.Equal("Classes", Title(cut));
        Assert.Equal("Stretch", cut.Find(".bw-class-name").TextContent);

        cut.Find("button.bw-back").Click();
        Assert.Equal("Discipline", Title(cut));
        cut.FindAll(".bw-row").Single(r => r.TextContent.Contains("2 classes")).Click();
        Assert.Equal("Teacher", Title(cut));
        Assert.Equal(["Any teacher", "Marko", "Olena"], Rows(cut));
    }

    [Fact]
    public void TeacherFirst_WhenTheStudioChoseIt()
    {
        var cut = RenderPage(WidgetFirstStep.Teacher, classes:
        [
            Class("Hatha", 1, 9, Olena, "Olena", "yoga"),
            Class("Stretch", 1, 19, Marko, "Marko", "stretching"),
        ]);

        Assert.Equal("Teacher", Title(cut));
        Assert.Equal(["Any teacher", "Marko", "Olena"], Rows(cut));
    }

    [Fact]
    public void AClassWithNoTeacher_IsReachableThroughAnyTeacherOnly()
    {
        var cut = RenderPage(WidgetFirstStep.Teacher, classes:
        [
            Class("Hatha", 1, 9, Olena, "Olena"),
            Class("Yin", 1, 11, Marko, "Marko"),
            Class("Open practice", 1, 13),
        ]);

        Assert.Equal(["Any teacher", "Marko", "Olena"], Rows(cut));
        cut.FindAll(".bw-row")[0].Click();

        Assert.Equal(3, cut.FindAll(".bw-class").Count);
    }

    [Fact]
    public void TheDayStrip_HasFourteenDays_OpensOnTheFirstWithAClass_AndDisablesTheRest()
    {
        var cut = RenderPage(WidgetFirstStep.Discipline, classes:
        [
            Class("Hatha", 2, 9, Olena, "Olena"),
            Class("Evening hatha", 2, 19, Olena, "Olena"),
            Class("Later hatha", 5, 13, Olena, "Olena"),
        ]);

        var days = cut.FindAll(".bw-day");
        Assert.Equal(14, days.Count);
        Assert.Equal(2, days.Count(d => !d.HasAttribute("disabled")));
        Assert.Equal("true", days[2].GetAttribute("aria-pressed"));
        Assert.Equal(["Morning", "Evening"], cut.FindAll(".bw-part").Select(p => p.TextContent));
        Assert.Equal(["Hatha", "Evening hatha"], cut.FindAll(".bw-class-name").Select(n => n.TextContent));

        days[5].Click();

        Assert.Equal(["Afternoon"], cut.FindAll(".bw-part").Select(p => p.TextContent));
        Assert.Equal("Later hatha", cut.Find(".bw-class-name").TextContent);
    }

    // The read spills into a fifteenth calendar day; the strip has fourteen. A class there must not be
    // counted in a step's rows and then be impossible to choose.
    [Fact]
    public void AClassBeyondTheLastDayOfTheStrip_IsNotCountedAndNotOffered()
    {
        var cut = RenderPage(WidgetFirstStep.Discipline, classes:
        [
            Class("Hatha", 13, 9, Olena, "Olena", "yoga"),
            Class("Out of range", 14, 1, Marko, "Marko", "stretching"),
        ]);

        // One discipline and one teacher remain, so both steps are skipped and the last day is open.
        Assert.Equal("Classes", Title(cut));
        Assert.Equal("true", cut.FindAll(".bw-day")[13].GetAttribute("aria-pressed"));
        Assert.Equal("Hatha", Assert.Single(cut.FindAll(".bw-class-name")).TextContent);
    }

    [Fact]
    public void AClassRow_ShowsPriceOrFree_AndTheFillAsDotsWithANumber()
    {
        var cut = RenderPage(WidgetFirstStep.Discipline, classes:
        [
            Class("Paid", 1, 9, Olena, "Olena", price: 35000, booked: 5, capacity: 12),
            Class("Free", 1, 11, Olena, "Olena", price: 0),
            Class("Unpriced", 1, 13, Olena, "Olena", price: null),
        ]);

        var prices = cut.FindAll(".bw-class-price").Select(p => p.TextContent.Trim()).ToList();
        Assert.Contains("350", prices[0]);
        Assert.Equal("Free", prices[1]);
        Assert.Equal(string.Empty, prices[2]);
        Assert.Contains("5", cut.FindAll(".bw-class-fill")[0].TextContent);
        Assert.Contains("12", cut.FindAll(".bw-class-fill")[0].TextContent);
        Assert.Contains("Olena", cut.FindAll(".bw-class-sub")[0].TextContent);
    }

    [Fact]
    public void ChoosingAClass_HandsItToTheFullBookingPage_ByARealLinkInTheStudiosColour()
    {
        var hatha = Class("Hatha", 1, 9, Olena, "Olena");
        var cut = RenderPage(WidgetFirstStep.Discipline, "#c08a7a", WidgetColour.DarkInk, hatha);

        cut.Find(".bw-class").Click();

        Assert.Equal("Booking", Title(cut));
        Assert.Equal("Hatha", cut.Find(".bw-chosen").TextContent);
        var link = cut.Find("a.bw-confirm");
        Assert.Equal($"/s/sintez/book/{hatha.SlotId}", link.GetAttribute("href"));
        Assert.Equal("_blank", link.GetAttribute("target"));
        Assert.Equal("noopener", link.GetAttribute("rel"));
        Assert.Equal("#c08a7a", link.QuerySelector("rect")!.GetAttribute("fill"));
        Assert.Contains("bw-confirm--dark-ink", link.ClassList);

        cut.Find("button.bw-back").Click();
        Assert.Equal("Classes", Title(cut));
    }

    // ADR-0024 §9 — no internal id leaves the origin. The teacher's id is used server-side to filter;
    // what is rendered is a positional key.
    [Fact]
    public void ATeachersId_NeverReachesTheMarkup()
    {
        var cut = RenderPage(WidgetFirstStep.Teacher, classes:
        [
            Class("Hatha", 1, 9, Olena, "Olena", "yoga"),
            Class("Stretch", 1, 19, Marko, "Marko", "stretching"),
        ]);
        Assert.DoesNotContain(Olena.ToString(), cut.Markup, StringComparison.OrdinalIgnoreCase);

        cut.FindAll(".bw-row").Single(r => r.TextContent.Contains("Olena")).Click();

        Assert.DoesNotContain(Olena.ToString(), cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Marko.ToString(), cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheFramesLanguage_IsAppliedToTheRender()
    {
        var before = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("en");
            _client.GetAsync("sintez", Arg.Any<CancellationToken>())
                .Returns(new BookingWidgetView("sintez", "Sintez", "#495e30", WidgetColour.LightInk, WidgetFirstStep.Discipline, []));
            Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo("/embed/s/sintez?lang=uk");

            var cut = Render<BookingWidgetPage>(p => p.Add(c => c.Slug, "sintez"));

            cut.WaitForAssertion(() => Assert.Contains("Найближчими двома тижнями", cut.Markup));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = before;
            System.Globalization.CultureInfo.CurrentCulture = before;
        }
    }
}
