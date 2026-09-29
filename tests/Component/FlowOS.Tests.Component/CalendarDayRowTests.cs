using Bunit;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// CalendarDayRow — the light interactive sibling of FlowFeedItem (fc-card), scoped to FlowCalendar's
// Month-mode day-panel (#6495). Trims the row to photo+name primary, hall+discipline secondary, HH:mm
// time; drops the eyebrow (shown only when the host says it varies), the relative-day label, the
// booking/tracked distinction, capacity, and any past/payment mark.
public sealed class CalendarDayRowTests : FlowOSTestContext
{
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
