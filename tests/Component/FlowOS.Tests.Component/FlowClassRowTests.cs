// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// components/FlowFeedItem/spec.md → The class row (D13-R1…R7, DEC-370), built by #8121: what the row draws, how it names itself to a screen reader, and that it
// replaces the person-focus card only while Release.Feed.ClassRow is on.
public sealed class FlowClassRowTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = new(2026, 10, 20, 12, 0, 0, TimeSpan.Zero);

    private static FeedEventItemDto Item(
        TimeSpan? startsIn = null, int minutes = 60, int? booked = 3, Guid? bookingId = null, int? attended = null,
        BookingPaymentMark payment = BookingPaymentMark.None, ClassFormat format = ClassFormat.InPerson, DateTimeOffset? original = null,
        DateTimeOffset? resume = null, string studio = "Простір Дихання", string teacher = "Марія Бондар")
    {
        var start = Now + (startsIn ?? TimeSpan.FromHours(2));
        return new FeedEventItemDto(
            Guid.NewGuid(), "Вечірня віньяса", start, start.AddMinutes(minutes), studio, teacher, CapacityTotal: 12, CapacityBooked: booked, BookingId: bookingId,
            AttendedCount: attended, PaymentMark: payment, Format: format, OriginalStart: original, ResumeAt: resume);
    }

    private IRenderedComponent<FlowClassRow> Render(IEventFeedItem item, bool clickable = false, bool hideEyebrow = true, string? alert = null) =>
        Render<FlowClassRow>(p =>
        {
            p.Add(x => x.Item, item).Add(x => x.HideEyebrow, hideEyebrow).Add(x => x.Now, Now);
            if (alert is not null)
                p.Add(x => x.Alert, alert);
            if (clickable)
                p.Add(x => x.OnOpen, EventCallback.Factory.Create(this, () => { }));
        });

    [Fact]
    public void TheRow_IsOneLine_TimeTitleTeacherShortThenTheState()
    {
        var cut = Render(Item(booked: 5));

        Assert.Equal("Вечірня віньяса", cut.Find(".cr-n").TextContent);
        Assert.Equal("Марія Б.", cut.Find(".cr-w").TextContent);
        Assert.Equal("5/12", cut.Find(".cr-s").TextContent.Trim());
        Assert.Empty(cut.FindAll(".cr-al"));
        var order = cut.Markup.IndexOf("cr-t", StringComparison.Ordinal) < cut.Markup.IndexOf("cr-n", StringComparison.Ordinal)
            && cut.Markup.IndexOf("cr-n", StringComparison.Ordinal) < cut.Markup.IndexOf("cr-s", StringComparison.Ordinal);
        Assert.True(order);
    }

    [Fact]
    public void TheRowsName_IsItsMeaning_StateAndAlertIncluded()
    {
        var cut = Render(Item(startsIn: TimeSpan.FromHours(-5), attended: 9), alert: "Відмітьте присутніх");

        var name = cut.Find(".cr").GetAttribute("aria-label")!;
        Assert.Contains("Вечірня віньяса", name);
        Assert.Contains("Марія Б.", name);
        Assert.Contains("9", name);
        Assert.Contains("Відмітьте присутніх", name);
    }

    [Fact]
    public void AMark_NamesItself_AndThePendingOneIsDashedByClass()
    {
        var paid = Render(Item(payment: BookingPaymentMark.Paid, bookingId: Guid.NewGuid()));
        var pending = Render(Item(payment: BookingPaymentMark.AwaitingPayment, bookingId: Guid.NewGuid()));

        Assert.False(string.IsNullOrWhiteSpace(paid.Find(".cr-mk").GetAttribute("aria-label")));
        Assert.Contains("cr-mk--paid", paid.Find(".cr-mk").ClassList);
        Assert.Contains("cr-mk--pending", pending.Find(".cr-mk").ClassList);
        Assert.NotEqual(paid.Find(".cr-mk").GetAttribute("aria-label"), pending.Find(".cr-mk").GetAttribute("aria-label"));
    }

    [Fact]
    public void TheDashedPendingMark_IsInTheCss()
    {
        var css = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "..", "src", "Web", "FlowOS.Web", "Components", "Shared", "FlowClassRow.razor.css"));

        Assert.Contains("border-style: dashed", css[css.IndexOf(".cr-mk--pending", StringComparison.Ordinal)..]);
    }

    [Fact]
    public void AnOnlineClass_CarriesAFormatMark_AnInPersonOneDoesNot()
    {
        var online = Render(Item(format: ClassFormat.Online));
        var hybrid = Render(Item(format: ClassFormat.Hybrid));
        var inPerson = Render(Item());

        Assert.Single(online.FindAll(".cr-m"));
        Assert.Single(hybrid.FindAll(".cr-m"));
        Assert.NotEqual(online.Find(".cr-m").GetAttribute("aria-label"), hybrid.Find(".cr-m").GetAttribute("aria-label"));
        Assert.Empty(inPerson.FindAll(".cr-m"));
    }

    [Fact]
    public void ThePastIsMuted_UnlessItHasAnAlert()
    {
        var plain = Render(Item(startsIn: TimeSpan.FromHours(-5)));
        var alerted = Render(Item(startsIn: TimeSpan.FromHours(-5)), alert: "Відмітьте присутніх");

        Assert.Contains("cr--muted", plain.Find(".cr").ClassList);
        Assert.DoesNotContain("cr--muted", alerted.Find(".cr").ClassList);
        Assert.Equal("Відмітьте присутніх", alerted.Find(".cr-al").TextContent);
    }

    [Fact]
    public void APausedClass_ShowsTheResumeTimeAsItsAlert()
    {
        var cut = Render(Item(startsIn: TimeSpan.FromMinutes(-10), resume: Now.AddMinutes(40)));

        Assert.Contains("Paused", cut.Find(".cr-al").TextContent); // the suite renders the default (en) resources
        Assert.Contains(":", cut.Find(".cr-al").TextContent);
        Assert.Equal("paused", cut.Find(".cr-s").TextContent.Trim());
    }

    [Fact]
    public void AMovedClass_StrikesTheOriginalTime_AndNamesTheNewOne()
    {
        var cut = Render(Item(startsIn: TimeSpan.FromHours(3), original: Now.AddHours(1)));

        Assert.Contains("cr--time-struck", cut.Find(".cr").ClassList);
        Assert.Contains("Moved to", cut.Find(".cr-al").TextContent);
    }

    [Fact]
    public void TheStudio_FollowsTheTeacherOnlyInAMixedFeed()
    {
        Assert.Single(Render(Item(), hideEyebrow: true).FindAll(".cr-w"));
        Assert.Equal(2, Render(Item(), hideEyebrow: false).FindAll(".cr-w").Count);
    }

    [Fact]
    public void AClickableRow_IsAButton_AndEnterOpensIt()
    {
        var opened = 0;
        var cut = Render<FlowClassRow>(p => p
            .Add(x => x.Item, Item())
            .Add(x => x.Now, Now)
            .Add(x => x.OnOpen, EventCallback.Factory.Create(this, () => opened++)));

        Assert.Equal("button", cut.Find(".cr").GetAttribute("role"));
        cut.Find(".cr").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        Assert.Equal(1, opened);
        Assert.Equal("article", Render(Item()).Find(".cr").GetAttribute("role"));
    }

    // ── the flag: FlowCard hands a class to the row only while Release.Feed.ClassRow is on ──

    [Fact]
    public void WithTheFlagOff_AClass_IsStillTheCard()
    {
        var cut = Render<FlowCard>(p => p.Add(x => x.Item, Item()));

        Assert.NotEmpty(cut.FindAll(".fc-card"));
        Assert.Empty(cut.FindAll(".cr"));
    }

    // Caught by the live run: `Alert="ClassAlert"` in Razor is the literal word, not the parameter — the row drew «ClassAlert» as its alert line.
    [Fact]
    public void WithTheFlagOn_TheHostsAlertText_ReachesTheRow_NotTheNameOfTheParameter()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.FeedClassRow));

        var cut = Render<FlowCard>(p => p
            .Add(x => x.Item, Item(startsIn: TimeSpan.FromHours(-5)))
            .Add(x => x.ClassAlert, "Відмітьте присутніх"));

        Assert.Equal("Відмітьте присутніх", cut.Find(".cr-al").TextContent);
        Assert.DoesNotContain("ClassAlert", cut.Markup);
    }

    [Fact]
    public void WithTheFlagOn_AClass_IsTheClassRow()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.FeedClassRow));

        var cut = Render<FlowCard>(p => p.Add(x => x.Item, Item()));

        Assert.NotEmpty(cut.FindAll(".cr"));
        Assert.Empty(cut.FindAll(".fc-card"));
    }
}
