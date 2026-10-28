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

    private IRenderedComponent<CalendarDayRow> RenderHosted(
        bool flagOn, bool mixedStudios = false, CalendarEventSource source = CalendarEventSource.Own, bool showSource = false, string? typeLabel = null)
    {
        Services.AddSingleton<IReleaseFlagGate>(flagOn ? new OnlyReleaseFlagGate(ReleaseFlags.FeedClassRow) : new OffReleaseFlagGate());
        return Render<CalendarDayRow>(p => p
            .Add(c => c.Item, ClassItem())
            .Add(c => c.Title, "Вечірня віньяса")
            .Add(c => c.MixedStudios, mixedStudios)
            .Add(c => c.Source, source)
            .Add(c => c.ShowSource, showSource)
            .Add(c => c.TypeLabel, typeLabel)
            .Add(c => c.OnOpen, EventCallback.Empty));
    }

    // #8135 — the day list takes the class row only while Release.Feed.ClassRow is on; off, the shipped row is untouched.
    [Fact]
    public void WithTheFlagOff_TheShippedRowIsDrawn_NotTheClassRow()
    {
        var cut = RenderHosted(flagOn: false);

        Assert.NotEmpty(cut.FindAll(".cdr"));
        Assert.Empty(cut.FindAll(".cr"));
    }

    [Fact]
    public void WithTheFlagOn_ADayRowOfAClass_IsTheClassRow()
    {
        var cut = RenderHosted(flagOn: true);

        Assert.NotEmpty(cut.FindAll(".cr"));
        Assert.Empty(cut.FindAll(".cdr"));
        Assert.Equal("5/12", cut.Find(".cr-s").TextContent.Trim());
    }

    // #8258 — the phone list by the boards draws the one-line row whatever Release.Feed.ClassRow says: time · name · state, no avatar, no chevron.
    [Fact]
    public void OnThePhoneBoard_AClassIsTheOneLineRow_WithTheClassRowFlagOff()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OffReleaseFlagGate());

        var cut = Render<CalendarDayRow>(p => p
            .Add(c => c.Item, ClassItem())
            .Add(c => c.Title, "Вечірня віньяса")
            .Add(c => c.PhoneBoard, true)
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.NotEmpty(cut.FindAll(".cr"));
        Assert.Empty(cut.FindAll(".cdr"));
        Assert.Empty(cut.FindAll(".cdr-av"));
        Assert.Equal("Вечірня віньяса", cut.Find(".cr-n").TextContent.Trim());
        Assert.Equal("5/12", cut.Find(".cr-s").TextContent.Trim());
    }

    [Fact]
    public void OffThePhoneBoard_TheFlagOffRow_IsUnchanged()
    {
        var cut = RenderHosted(flagOn: false);

        Assert.NotEmpty(cut.FindAll(".cdr-av"));
        Assert.Empty(cut.FindAll(".cr"));
    }

    [Fact]
    public void WithTheFlagOn_NoItem_KeepsTheShippedRow()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.FeedClassRow));

        var cut = Render<CalendarDayRow>(p => p.Add(c => c.Title, "Class").Add(c => c.OnOpen, EventCallback.Empty));

        Assert.NotEmpty(cut.FindAll(".cdr"));
        Assert.Empty(cut.FindAll(".cr"));
    }

    // The two things the calendar keeps of its own: the source chip above the state, and «Індивідуальне» as a plain word after the teacher.
    [Fact]
    public void TheSourceChip_RidesAboveTheState_AndIsPartOfTheRowsName()
    {
        var cut = RenderHosted(flagOn: true, source: CalendarEventSource.FollowedTeacher, showSource: true);

        var column = cut.Find(".cr-sc");
        Assert.NotNull(column.QuerySelector(".csm"));
        Assert.NotNull(column.QuerySelector(".cr-s"));
        Assert.Contains("csm", column.Children[0].ClassName);
        Assert.Contains("cr-s", column.Children[1].ClassName);
        Assert.Contains(column.QuerySelector(".csm")!.TextContent, cut.Find(".cr").GetAttribute("aria-label"));
    }

    // What the calendar's own items carry is less than the feed's: no capacity, so the state slot is empty. The row still draws, and the chip is not alone in a broken row.
    [Fact]
    public void ACalendarItemWithNoCapacity_StillDrawsTheRow_WithTheChipAndAnEmptyState()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.FeedClassRow));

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
        var cut = RenderHosted(flagOn: true, source: CalendarEventSource.Own, showSource: true);

        Assert.Empty(cut.FindAll(".csm"));
        Assert.Empty(cut.FindAll(".cr-sc"));
    }

    [Fact]
    public void TheIndividualWord_FollowsTheTeacher_AsAPlainWord_NotInTheStateSlot()
    {
        var cut = RenderHosted(flagOn: true, typeLabel: "Individual");

        var words = cut.FindAll(".cr-w").Select(w => w.TextContent).ToList();
        Assert.Equal(["Марія Б.", "Individual"], words);
        Assert.DoesNotContain("Individual", cut.Find(".cr-s").TextContent);
    }

    // The positive half and the negative half are two tests: a context takes its services once.
    [Fact]
    public void ADayThatMixesStudios_NamesTheStudio_AfterTheTeacher() =>
        Assert.Contains("Простір Дихання", RenderHosted(flagOn: true, mixedStudios: true).Find(".cr-b").TextContent);

    [Fact]
    public void ADayOfOneStudio_DropsTheStudio() =>
        Assert.DoesNotContain("Простір Дихання", RenderHosted(flagOn: true, mixedStudios: false).Find(".cr-b").TextContent);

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
