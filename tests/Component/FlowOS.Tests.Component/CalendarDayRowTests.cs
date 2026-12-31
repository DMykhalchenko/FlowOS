using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.Feed;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// CalendarDayRow — the light interactive sibling of FlowFeedItem (fc-card), scoped to FlowCalendar's
// Month-mode day-panel (#6495). Trims the row to photo+name primary, hall+discipline secondary, HH:mm
// time; drops the eyebrow (shown only when the host says it varies), the relative-day label, the
// booking/tracked distinction, capacity, and any past/payment mark.
public sealed class CalendarDayRowTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Start = new(2027, 3, 2, 16, 0, 0, TimeSpan.Zero);

    private static FeedEventItemDto ClassItem(bool individual = false) =>
        new(Guid.NewGuid(), "Вечірня віньяса", Start, Start.AddHours(1), "Простір Дихання", "Марія Бондар", CapacityTotal: 12, CapacityBooked: 5, IsIndividual: individual);

    // #12800 — the day list is the same FlowClassRow as the feed, so a booking paid at the place says so there too, and one payable on screen does not.
    [Fact]
    public void ABookingPaidAtThePlace_CarriesTheQuietLine_AndAnOnlineOneDoesNot()
    {
        var owed = ClassItem() with { BookingId = Guid.NewGuid(), PaymentMark = BookingPaymentMark.AwaitingPayment, DueKopecks = 30000 };

        var onSite = Render<CalendarDayRow>(p => p.Add(c => c.Item, owed with { OnSiteOnly = true }).Add(c => c.Title, "Вечірня віньяса").Add(c => c.OnOpen, EventCallback.Empty));
        var online = Render<CalendarDayRow>(p => p.Add(c => c.Item, owed).Add(c => c.Title, "Вечірня віньяса").Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Contains("300", onSite.Find(".cr-nt").TextContent);
        Assert.Empty(online.FindAll(".cr-nt"));
    }

    private IRenderedComponent<CalendarDayRow> RenderHosted(
        bool mixedStudios = false, CalendarEventSource source = CalendarEventSource.Own, bool showSource = false, string? typeLabel = null)
    {
        return Render<CalendarDayRow>(p => p
            .Add(c => c.Item, ClassItem())
            .Add(c => c.Title, "Вечірня віньяса")
            .Add(c => c.MixedStudios, mixedStudios)
            .Add(c => c.Source, source)
            .Add(c => c.ShowSource, showSource)
            .Add(c => c.TypeLabel, typeLabel)
            .Add(c => c.OnOpen, EventCallback.Empty));
    }

    // #13874 — a photo is the key of a file of the server; the app, which is not that server, brings its whole address.
    [Theory]
    [InlineData("faces/a.webp", "/media/faces/a.webp")]
    [InlineData("https://flowos.in.ua/media/faces/a.webp", "https://flowos.in.ua/media/faces/a.webp")]
    public void ThePhotoOfARow_IsTheServersFile_OrTheAddressItCameWith(string photo, string expected)
    {
        var cut = Render<CalendarDayRow>(p => p.Add(c => c.AvatarRef, photo).Add(c => c.Title, "Оля").Add(c => c.OnOpen, EventCallback.Empty));

        Assert.StartsWith(expected, cut.Find("image").GetAttribute("href"), StringComparison.Ordinal);
    }

    [Fact]
    public void ADayRowOfAClass_IsTheClassRow()
    {
        var cut = RenderHosted();

        Assert.NotEmpty(cut.FindAll(".cr"));
        Assert.Empty(cut.FindAll(".cdr"));
        Assert.Equal("5/12", cut.Find(".cr-s").TextContent.Trim());
    }

    // #8258 — the one-line row: time · name · state, no avatar, no chevron.
    [Fact]
    public void AClassIsTheOneLineRow_WithNoAvatar()
    {
        var cut = Render<CalendarDayRow>(p => p
            .Add(c => c.Item, ClassItem())
            .Add(c => c.Title, "Вечірня віньяса")
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.NotEmpty(cut.FindAll(".cr"));
        Assert.Empty(cut.FindAll(".cdr"));
        Assert.Empty(cut.FindAll(".cdr-av"));
        Assert.Equal("Вечірня віньяса", cut.Find(".cr-n").TextContent.Trim());
        Assert.Equal("5/12", cut.Find(".cr-s").TextContent.Trim());
    }

    [Fact]
    public void NoItem_KeepsTheShippedRow()
    {

        var cut = Render<CalendarDayRow>(p => p.Add(c => c.Title, "Class").Add(c => c.OnOpen, EventCallback.Empty));

        Assert.NotEmpty(cut.FindAll(".cdr"));
        Assert.Empty(cut.FindAll(".cr"));
    }

    // The two things the calendar keeps of its own: the source chip above the state, and «Індивідуальне» as a plain word after the teacher.
    [Fact]
    public void TheSourceChip_RidesAboveTheState_AndIsPartOfTheRowsName()
    {
        var cut = RenderHosted(source: CalendarEventSource.FollowedTeacher, showSource: true);

        var column = cut.Find(".cr-sc");
        Assert.NotNull(column.QuerySelector(".csm"));
        Assert.NotNull(column.QuerySelector(".cr-s"));
        Assert.Contains("csm", column.Children[0].ClassName);
        Assert.Contains("cr-s", column.Children[1].ClassName);
        Assert.Contains(column.QuerySelector(".csm")!.TextContent, cut.Find(".cr").GetAttribute("aria-label"));
    }

    // #10655: the row's name must say what the row shows; a class «поруч» is not one the viewer keeps in favourites.
    [Fact]
    public void ANearbyClass_IsNamedByItsOwnWord_InTheRowsName()
    {
        var cut = RenderHosted(source: CalendarEventSource.Nearby, showSource: true);

        var word = cut.Find(".csm--nearby").TextContent;
        var name = cut.Find(".cr").GetAttribute("aria-label");
        Assert.Contains(word, name);
        var followed = Render<CalendarSourceMark>(p => p.Add(c => c.Source, CalendarEventSource.FollowedTeacher)).Find(".csm").TextContent;
        Assert.DoesNotContain(followed, name);
    }

    // What the calendar's own items carry is less than the feed's: no capacity, so the state slot is empty. The row still draws, and the chip is not alone in a broken row.
    [Fact]
    public void ACalendarItemWithNoCapacity_StillDrawsTheRow_WithTheChipAndAnEmptyState()
    {

        var cut = Render<CalendarDayRow>(p => p
            .Add(c => c.Item, new FeedEventItemDto(Guid.NewGuid(), "Вечірня віньяса", Start, Start.AddHours(1), "Простір Дихання", "Марія Бондар"))
            .Add(c => c.Title, "Вечірня віньяса")
            .Add(c => c.Source, CalendarEventSource.FollowedStudio)
            .Add(c => c.ShowSource, true)
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.NotEmpty(cut.FindAll(".cr"));
        Assert.NotEmpty(cut.FindAll(".cr-sc .csm"));
        Assert.Equal(string.Empty, cut.Find(".cr-s").TextContent.Trim());
    }

    [Fact]
    public void AnOwnClass_DrawsNoChip_AndNoWrapper()
    {
        var cut = RenderHosted(source: CalendarEventSource.Own, showSource: true);

        Assert.Empty(cut.FindAll(".csm"));
        Assert.Empty(cut.FindAll(".cr-sc"));
    }

    [Fact]
    public void TheIndividualWord_FollowsTheTeacher_AsAPlainWord_NotInTheStateSlot()
    {
        var cut = RenderHosted(typeLabel: "Individual");

        var words = cut.FindAll(".cr-w").Select(w => w.TextContent).ToList();
        Assert.Equal(["Марія Б.", "Individual"], words);
        Assert.DoesNotContain("Individual", cut.Find(".cr-s").TextContent);
    }

    // The positive half and the negative half are two tests: a context takes its services once.
    [Fact]
    public void ADayThatMixesStudios_NamesTheStudio_AfterTheTeacher() =>
        Assert.Contains("Простір Дихання", RenderHosted(mixedStudios: true).Find(".cr-b").TextContent);

    [Fact]
    public void ADayOfOneStudio_DropsTheStudio() =>
        Assert.DoesNotContain("Простір Дихання", RenderHosted(mixedStudios: false).Find(".cr-b").TextContent);

    [Fact]
    public void RendersTitleDetailAndTime()
    {
        var cut = Render<CalendarDayRow>(p => p
            .Add(c => c.Title, "Харитина Мамій")
            .Add(c => c.Detail, "Зал 1 · Хатха-йога")
            .Add(c => c.Time, "18:00")
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Equal("Харитина Мамій", cut.Find(".cdr-title").TextContent);
        Assert.Equal("Зал 1 · Хатха-йога", cut.Find(".cdr-detail").TextContent);
        Assert.Equal("18:00", cut.Find(".cdr-time").TextContent);
    }

    // #6495 review — every real IEventFeedItem the calendar renders (BookingFeedItem, SlotFeedItem,
    // ScheduleSlotFeedItem) carries a null AccentElement, so a null/unrecognized Element must still
    // derive a coloured discipline (mirrors FlowCard's own DeriveElement fallback) rather than falling
    // through to FlowAvatar's neutral default, which would grey out every production row.
    [Fact]
    public void NoElement_StillDerivesADisciplineTint_NotNeutral()
    {
        var cut = Render<CalendarDayRow>(p => p
            .Add(c => c.Title, "Class")
            .Add(c => c.OnOpen, EventCallback.Empty));

        // FlowAvatar renders an aura gradient (id="nbo-...") only when Disciplines is non-empty
        // (component-canon §7) — a neutral core has no such gradient at all.
        Assert.NotEmpty(cut.FindAll("radialGradient[id^='nbo-']"));
    }

    [Fact]
    public void NoEyebrow_RendersNoEyebrowElement()
    {
        var cut = Render<CalendarDayRow>(p => p
            .Add(c => c.Title, "Class")
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Empty(cut.FindAll(".cdr-eyebrow"));
    }

    // #5948 — the host decides eyebrow visibility over the day's own loaded set (FeedEyebrowPolicy),
    // never the row itself; this row's own contract is simply "render it when given one".
    [Fact]
    public void WithEyebrow_RendersIt()
    {
        var cut = Render<CalendarDayRow>(p => p
            .Add(c => c.Title, "Class")
            .Add(c => c.Eyebrow, "Sunrise Yoga")
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Equal("Sunrise Yoga", cut.Find(".cdr-eyebrow").TextContent);
    }

    [Fact]
    public void NoDetailOrTime_RendersNeitherElement()
    {
        var cut = Render<CalendarDayRow>(p => p
            .Add(c => c.Title, "Class")
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Empty(cut.FindAll(".cdr-detail"));
        Assert.Empty(cut.FindAll(".cdr-time"));
    }

    [Fact]
    public void Click_InvokesOnOpen()
    {
        var opened = false;
        var cut = Render<CalendarDayRow>(p => p
            .Add(c => c.Title, "Class")
            .Add(c => c.OnOpen, EventCallback.Factory.Create(this, () => opened = true)));

        cut.Find(".cdr").Click();

        Assert.True(opened);
    }

    [Theory]
    [InlineData("Enter")]
    [InlineData(" ")]
    public void KeyDown_ActivationKeys_InvokeOnOpen(string key)
    {
        var opened = false;
        var cut = Render<CalendarDayRow>(p => p
            .Add(c => c.Title, "Class")
            .Add(c => c.OnOpen, EventCallback.Factory.Create(this, () => opened = true)));

        cut.Find(".cdr").KeyDown(key);

        Assert.True(opened);
    }

    // #6495 — this row is deliberately chevron-less and depth-ladder-less: no fc-open, fc-dot, fc-cap,
    // fc-past-label or fc-booked-label anywhere, unlike its FlowCard sibling.
    [Fact]
    public void RendersNoFlowCardOnlyAffordances()
    {
        var cut = Render<CalendarDayRow>(p => p
            .Add(c => c.Title, "Class")
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Empty(cut.FindAll(".fc-open"));
        Assert.Empty(cut.FindAll(".fc-dot"));
        Assert.Empty(cut.FindAll(".fc-cap"));
        Assert.Empty(cut.FindAll(".fc-past-label"));
        Assert.Empty(cut.FindAll(".fc-booked-label"));
    }
}
