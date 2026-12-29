using System.Globalization;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #8390 — the «Розклад» sheet over the phone front door (board SpaceSched). Each negative carries its control in the
// same test: an "absent" claim must fail for a sheet that simply rendered nothing.
public sealed class StudioScheduleSheetTests : FlowOSTestContext
{
    private const string Slug = "demo-studio";

    private DateTime Today => Services.GetRequiredService<StudioTime>().Today;

    private AvailableSlotDto SlotOn(DateTime studioDay, int hour, string title, int available = 9, long? price = 30000, string? teacher = "Марія Бондар")
    {
        var studio = Services.GetRequiredService<StudioTime>();
        var local = studioDay.AddHours(hour);
        var guess = new DateTimeOffset(local, studio.ToDisplay(DateTimeOffset.UtcNow).Offset).ToUniversalTime();
        // The studio's offset on THAT day, not now's: on the night the clocks change they differ, and the class lands an hour off.
        var utc = guess + (local - studio.ToDisplay(guess).DateTime);
        return new AvailableSlotDto(Guid.NewGuid(), title, utc, utc.AddHours(1), 12, available, teacher, PriceKopecks: price);
    }

    private IRenderedComponent<StudioScheduleSheet> Render(StudioPublicHome home, string? day = null) =>
        Render<StudioScheduleSheet>(p => p.Add(c => c.Home, home).Add(c => c.Slug, Slug).Add(c => c.Day, day));

    private static StudioPublicHome Home(AvailableSlotDto[] slots, bool isBookingOpen = true, string? logoRef = null) =>
        new("Demo Studio", Slug, null, "Київ", null, null, slots, [], [], isBookingOpen, LogoRef: logoRef);

    [Fact]
    public void Strip_HasSevenDays_StartingToday_AndMarksOnlyDaysWithClasses()
    {
        var cut = Render(Home([SlotOn(Today.AddDays(2), 19, "Віньяса")]));

        var days = cut.FindAll(".shs-day");
        Assert.Equal(7, days.Count);
        Assert.Equal(Today.Day.ToString(CultureInfo.CurrentCulture), days[0].QuerySelector(".shs-num")!.TextContent);
        // Control: the day with the class has the dot, so "the others have none" is not a statement about a strip without dots.
        Assert.Single(cut.FindAll(".shs-dot--has"));
        Assert.NotNull(days[2].QuerySelector(".shs-dot--has"));
    }

    // D52-K32 (#13763) — the seven days lead to the month, whether or not the chosen day has a class.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheSheet_LeadsToTheWholeSchedule(bool hasClasses)
    {
        var cut = Render(Home(hasClasses ? [SlotOn(Today, 19, "Віньяса")] : []));

        Assert.Equal($"/s/{Slug}/classes", cut.Find("a.cml-month").GetAttribute("href"));
    }

    [Fact]
    public void NoDayRequested_OpensOnTheFirstDayThatHasClasses()
    {
        var cut = Render(Home([SlotOn(Today.AddDays(3), 10, "Ранкова практика")]));

        var selected = cut.FindAll("[role=tab][aria-selected=true]");
        Assert.Single(selected);
        Assert.Contains("shs-day--on", selected[0].ClassName);
        Assert.Equal(Today.AddDays(3).Day.ToString(CultureInfo.CurrentCulture), selected[0].QuerySelector(".shs-num")!.TextContent);
        Assert.Contains("Ранкова практика", cut.Markup);
    }

    [Fact]
    public void RequestedDay_ShowsThatDaysClassesOnly()
    {
        var chosen = Today.AddDays(1);
        var cut = Render(
            Home([SlotOn(Today, 9, "Сьогоднішнє"), SlotOn(chosen, 18, "Завтрашнє")]),
            day: chosen.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

        var shown = cut.Find(".shs-list:not([hidden])").TextContent;
        Assert.Contains("Завтрашнє", shown);
        Assert.DoesNotContain("Сьогоднішнє", shown);
        // Control: the other day is not gone, it is in the page behind `hidden` — that is what lets the strip switch without a request.
        Assert.Contains("Сьогоднішнє", cut.Markup);
    }

    [Fact]
    public void AnUnparseableOrOutOfStripDay_FallsBackInsteadOfFailing()
    {
        var slot = SlotOn(Today.AddDays(1), 9, "Є");

        Assert.Contains("Є", Render(Home([slot]), day: "not-a-date").Markup);
        Assert.Contains("Є", Render(Home([slot]), day: Today.AddDays(30).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Markup);
    }

    [Fact]
    public void Row_ShowsTimeTitleAndTeacher_AndPlacesOnlyWhenFew()
    {
        var cut = Render(Home([
            SlotOn(Today, 19, "Вечірня віньяса", available: 4),
            SlotOn(Today, 20, "Інь-йога", available: 8, teacher: "Олена Коваль")]));

        var rows = cut.FindAll(".shs-row");
        Assert.Equal(2, rows.Count);
        Assert.Contains("19:00", rows[0].QuerySelector(".shs-time")!.TextContent);
        Assert.Equal("Марія Бондар", rows[0].QuerySelector(".shs-who .prs-person")!.TextContent);
        Assert.StartsWith(" · 4 ", rows[0].QuerySelector(".shs-who .prs-seats")!.TextContent, StringComparison.Ordinal);
        Assert.Contains("4", rows[0].QuerySelector(".shs-who")!.TextContent);
        Assert.Equal("Олена Коваль", rows[1].QuerySelector(".shs-who")!.TextContent);
    }

    [Fact]
    public void Chip_ReadsPriceFreeOrBook_AndLinksIntoTheBooking()
    {
        var paid = SlotOn(Today, 9, "Платне", price: 30000);
        var free = SlotOn(Today, 10, "Безкоштовне", price: 0);
        var unpriced = SlotOn(Today, 11, "Без ціни", price: null);

        var chips = Render(Home([paid, free, unpriced])).FindAll(".shs-chip");

        Assert.Equal(3, chips.Count);
        Assert.Equal("300\u00A0₴", chips[0].TextContent.Trim());
        Assert.Equal($"/s/{Slug}/book/{paid.Id}", chips[0].GetAttribute("href"));
        Assert.Equal("free", chips[1].TextContent.Trim());
        Assert.Equal("Book", chips[2].TextContent.Trim());
    }

    [Fact]
    public void BookingNotYetOpen_ChipsAreNotLinks()
    {
        var slot = SlotOn(Today, 9, "Платне");

        var cut = Render(Home([slot], isBookingOpen: false));

        // Control: the row and its chip are there, so "no link" is about the chip and not about an empty sheet.
        Assert.Single(cut.FindAll(".shs-chip"));
        Assert.Empty(cut.FindAll($"a[href='/s/{Slug}/book/{slot.Id}']"));
    }

    [Fact]
    public void NoClassesAtAll_SaysSo_AndAClassFreeDayInAWeekWithClassesSaysThat()
    {
        // Every day's list is in the page (the strip switches in place), so a studio with no classes says so in each of the seven.
        Assert.Equal(7, Render(Home([])).FindAll(".shs-empty").Count);

        var cut = Render(
            Home([SlotOn(Today.AddDays(2), 9, "Є")]),
            day: Today.AddDays(4).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Assert.Equal("No classes on this day", cut.Find(".shs-list:not([hidden]) .shs-empty").TextContent.Trim());
    }

    [Fact]
    public void Closing_IsALinkBackToTheBarePage_AndADayIsALinkInTheSheet()
    {
        var cut = Render(Home([SlotOn(Today, 9, "Є")]));

        Assert.Equal($"/s/{Slug}", cut.Find("a.shs-scrim").GetAttribute("href"));
        Assert.All(cut.FindAll("[role=tab]"), tab =>
        {
            var iso = tab.GetAttribute("data-sheet-day")!;
            Assert.Equal($"shs-panel-{iso}", tab.GetAttribute("aria-controls"));
            Assert.Equal($"shs-panel-{iso}", cut.Find($"[role=tabpanel][id='shs-panel-{iso}']").Id);
        });
        Assert.Equal(7, cut.FindAll("[role=tabpanel]").Count);
        Assert.Single(cut.FindAll("[role=tabpanel]:not([hidden])"));
        Assert.StartsWith($"/s/{Slug}?sheet=sched&day=", cut.FindAll(".shs-day")[1].GetAttribute("href"));
    }

    [Fact]
    public void Mark_IsTheLogoWhenThereIsOne_AndTheInitialsWhenNot()
    {
        Assert.Equal("/media/logo-ref", Render(Home([], logoRef: "logo-ref")).Find(".shs-mark-img").GetAttribute("src"));

        var plain = Render(Home([]));
        Assert.Empty(plain.FindAll(".shs-mark-img"));
        Assert.Equal("DS", plain.Find(".shs-mark").TextContent.Trim());
    }
}
