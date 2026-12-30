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
        DateTimeOffset? resume = null, string studio = "Простір Дихання", string teacher = "Марія Бондар", int? queue = null, int? place = null)
    {
        var start = Now + (startsIn ?? TimeSpan.FromHours(2));
        return new FeedEventItemDto(
            Guid.NewGuid(), "Вечірня віньяса", start, start.AddMinutes(minutes), studio, teacher, CapacityTotal: 12, CapacityBooked: booked, BookingId: bookingId,
            AttendedCount: attended, PaymentMark: payment, Format: format, OriginalStart: original, ResumeAt: resume, QueueCount: queue, QueuePlace: place);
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

    // DEC-255 (#7432, boards SubstStudent, ActualSubst): a class whose leader was replaced adds «· заміна» to the leader's name; one that still looks for a replacement says so where
    // the name stood, in its own terracotta class.
    [Fact]
    public void AReplacedLeader_AddsReplacementToTheName()
    {
        var cut = Render(Item() with { LeaderReplaced = true });

        Assert.Equal("Марія Б. · replacement", cut.Find(".cr-w").TextContent.Trim());
        Assert.DoesNotContain("cr-w--seeking", cut.Find(".cr-w").ClassName);
    }

    [Fact]
    public void AClassLookingForAReplacement_SaysSoInPlaceOfTheLeader()
    {
        var cut = Render(Item() with { SeekingReplacement = true });

        Assert.Equal("looking for a replacement", cut.Find(".cr-w").TextContent.Trim());
        Assert.Contains("cr-w--seeking", cut.Find(".cr-w").ClassName);
        Assert.DoesNotContain("Марія", cut.Find(".cr").TextContent);
    }

    // #8147: the person's own place in the line is the row's state — «у черзі · 2», no «+N» mark (that is the host's count) — and the row's name carries it.
    [Fact]
    public void AClassThePersonWaitsFor_SaysInQueueAndThePlace_AsItsState()
    {
        var cut = Render(Item(booked: 12, place: 2));

        Assert.Equal("in queue · 2", cut.Find(".cr-s").TextContent.Trim());
        Assert.Contains("cr-s--queued", cut.Find(".cr-s").ClassName);
        Assert.Empty(cut.FindAll(".cr-mk--queue"));
        Assert.Contains("in queue · 2", cut.Find(".cr").GetAttribute("aria-label"));
    }

    [Fact]
    public void AFullClassWithAQueue_DrawsPlusN_BesideFull_AndNamesItInTheRowsName()
    {
        var cut = Render(Item(booked: 12, queue: 2));

        Assert.Equal("+2", cut.Find(".cr-mk--queue").TextContent);
        Assert.Contains("Full", cut.Find(".cr-s").TextContent);
        Assert.Contains("in the queue, 2", cut.Find(".cr").GetAttribute("aria-label"));
    }

    [Fact]
    public void TheHostsMoneyLine_IsTheAlertLine_WithTheDashedMark()
    {
        var cut = Render<FlowClassRow>(p => p
            .Add(x => x.Item, Item(startsIn: TimeSpan.FromHours(-5)))
            .Add(x => x.HideEyebrow, true).Add(x => x.Now, Now)
            .Add(x => x.Alert, "2 unpaid · 700 ₴").Add(x => x.AlertKind, ClassRowAlertKind.Unpaid));

        Assert.Equal("2 unpaid · 700 ₴", cut.Find(".cr-al").TextContent);
        Assert.Single(cut.FindAll(".cr-mk--pending"));
        Assert.Contains("2 unpaid · 700 ₴", cut.Find(".cr").GetAttribute("aria-label"));
        Assert.DoesNotContain("cr--muted", cut.Find(".cr").ClassName);
    }

    [Fact]
    public void ARefundLine_IsDrawnOnACancelledClass_WithNoMoneyMark()
    {
        var cut = Render<FlowClassRow>(p => p
            .Add(x => x.Item, Item(startsIn: TimeSpan.FromHours(-5)))
            .Add(x => x.HideEyebrow, true).Add(x => x.Now, Now)
            .Add(x => x.Alert, "Refund 3 payments · 1 050 ₴").Add(x => x.AlertKind, ClassRowAlertKind.RefundOwed));

        Assert.Equal("Refund 3 payments · 1 050 ₴", cut.Find(".cr-al").TextContent);
        Assert.Empty(cut.FindAll(".cr-mk"));
    }

    // #13029 (boards ActualIndividual, DeskActualIndividual, spec → An individual session has no meter): a seat of one has no «n/m», and the empty slot moved the row.
    [Fact]
    public void AnIndividualClass_SaysItsWordWhereTheFigureStands_NotAfterTheTeacher()
    {
        var cut = Render(Item(booked: 0) with { IsIndividual = true });

        var slot = cut.Find(".cr-s");
        Assert.Equal("Individual", slot.TextContent.Trim());
        Assert.Contains("cr-s--individual", slot.ClassList);
        Assert.Equal(["Марія Б."], cut.FindAll(".cr-w").Select(w => w.TextContent).ToArray());
    }

    [Fact]
    public void AnIndividualClassWithAStateOfItsOwn_KeepsThatState()
    {
        var cut = Render(Item(booked: 1, bookingId: Guid.NewGuid()) with { IsIndividual = true });

        Assert.DoesNotContain("Individual", cut.Find(".cr-s").TextContent);
        Assert.DoesNotContain("cr-s--individual", cut.Find(".cr-s").ClassList);
    }

    [Fact]
    public void AGroupClass_HasNoIndividualWord() => Assert.DoesNotContain("cr-s--individual", Render(Item(booked: 5)).Find(".cr-s").ClassList);

    [Fact]
    public void AClassNobodyWaitsFor_DrawsNoQueueMark() => Assert.Empty(Render(Item(booked: 12, queue: 0)).FindAll(".cr-mk--queue"));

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

    // Review of #8137: inside a button a child's own aria-label is not read, so the marks (and the format) are named in the ROW's name; the marks themselves are presentational.
    [Fact]
    public void TheMarks_AreInTheRowsAccessibleName_AndArePresentationalThemselves()
    {
        var paid = Render(Item(payment: BookingPaymentMark.Paid, bookingId: Guid.NewGuid()), clickable: true);
        var pending = Render(Item(payment: BookingPaymentMark.AwaitingPayment, bookingId: Guid.NewGuid()), clickable: true);
        var membership = Render(Item(payment: BookingPaymentMark.Membership, bookingId: Guid.NewGuid()), clickable: true);

        Assert.Contains("Paid", paid.Find(".cr").GetAttribute("aria-label"), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Awaiting", pending.Find(".cr").GetAttribute("aria-label"), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Membership", membership.Find(".cr").GetAttribute("aria-label"), StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual(paid.Find(".cr").GetAttribute("aria-label"), pending.Find(".cr").GetAttribute("aria-label"));
        Assert.Equal("true", paid.Find(".cr-mk").GetAttribute("aria-hidden"));
        Assert.Contains("cr-mk--paid", paid.Find(".cr-mk").ClassList);
        Assert.Contains("cr-mk--pending", pending.Find(".cr-mk").ClassList);
    }

    [Fact]
    public void TheDashedPendingMark_IsInTheCss()
    {
        var css = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "..", "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowClassRow.razor.css"));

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
        Assert.Contains("online", online.Find(".cr").GetAttribute("aria-label"), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("hybrid", hybrid.Find(".cr").GetAttribute("aria-label"), StringComparison.OrdinalIgnoreCase);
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
    public void AClickableRow_IsANativeButton_AndAStaticOneIsAnArticle()
    {
        var opened = 0;
        var cut = Render<FlowClassRow>(p => p
            .Add(x => x.Item, Item())
            .Add(x => x.Now, Now)
            .Add(x => x.OnOpen, EventCallback.Factory.Create(this, () => opened++)));

        // A real <button>: the browser turns Enter and Space into this click, and Space does not scroll the page — nothing of ours handles keys (review of #8137).
        Assert.Equal("BUTTON", cut.Find(".cr").TagName);
        cut.Find(".cr").Click();
        Assert.Equal(1, opened);
        Assert.Equal("article", Render(Item()).Find(".cr").GetAttribute("role"));
        Assert.Equal("DIV", Render(Item()).Find(".cr").TagName);
    }

    // ── FlowCard hands every timed class to the row ──

    // Caught by the live run: `Alert="ClassAlert"` in Razor is the literal word, not the parameter — the row drew «ClassAlert» as its alert line.
    [Fact]
    public void TheHostsAlertText_ReachesTheRow_NotTheNameOfTheParameter()
    {

        var cut = Render<FlowCard>(p => p
            .Add(x => x.Item, Item(startsIn: TimeSpan.FromHours(-5)))
            .Add(x => x.ClassAlert, "Відмітьте присутніх"));

        Assert.Equal("Відмітьте присутніх", cut.Find(".cr-al").TextContent);
        Assert.DoesNotContain("ClassAlert", cut.Markup);
    }

    // #12800 (board ActualStudentOnSite) — «Оплата на місці · 300 ₴» is a plain line of facts: it reaches the row from FlowCard, in its own quiet element and never in the alert's.
    [Fact]
    public void TheHostsNote_ReachesTheRow_AsAQuietLine_NotAnAlert()
    {
        var cut = Render<FlowCard>(p => p
            .Add(x => x.Item, Item(startsIn: TimeSpan.FromHours(30)))
            .Add(x => x.ClassNote, "Pay at the place · 300 ₴"));

        Assert.Equal("Pay at the place · 300 ₴", cut.Find(".cr-nt").TextContent);
        Assert.Empty(cut.FindAll(".cr-al"));
        Assert.Contains("Pay at the place", cut.Find(".cr").GetAttribute("aria-label") ?? cut.Find(".cr").TextContent);
    }

    // #12800 (board ActualStudentOnSite) — the dashed ₴ means money to chase; a booking paid at the place has none, while the same booking payable on screen keeps it.
    [Fact]
    public void ABookingPaidAtThePlace_DrawsNoPendingMark_ButAnOnlineOneDoes()
    {
        var onlineItem = Item(bookingId: Guid.NewGuid(), payment: BookingPaymentMark.AwaitingPayment);
        var onSiteItem = onlineItem with { OnSiteOnly = true };

        Assert.Single(Render(onlineItem).FindAll(".cr-mk--pending"));
        Assert.Empty(Render(onSiteItem).FindAll(".cr-mk--pending"));
    }

    [Fact]
    public void WithNoNote_TheRowDrawsNoNoteElement()
    {
        var cut = Render<FlowCard>(p => p.Add(x => x.Item, Item(startsIn: TimeSpan.FromHours(30))));

        Assert.Empty(cut.FindAll(".cr-nt"));
    }

    // #8166 — the host decides over its loaded set whether a class row names its studio: HideStudio overrides the old card's HideEyebrow, and null follows it.
    [Fact]
    public void HideStudio_OverridesTheEyebrowRule_ForAClassRow_AndNullFollowsIt()
    {

        var named = Render<FlowCard>(p => p.Add(x => x.Item, Item()).Add(x => x.HideEyebrow, false).Add(x => x.HideStudio, false));
        Assert.Contains("Простір Дихання", named.Find(".cr-b").TextContent);

        var hidden = Render<FlowCard>(p => p.Add(x => x.Item, Item()).Add(x => x.HideEyebrow, false).Add(x => x.HideStudio, true));
        Assert.DoesNotContain("Простір Дихання", hidden.Find(".cr-b").TextContent);

        var following = Render<FlowCard>(p => p.Add(x => x.Item, Item()).Add(x => x.HideEyebrow, true));
        Assert.DoesNotContain("Простір Дихання", following.Find(".cr-b").TextContent);
    }

    [Fact]
    public void AClass_IsTheClassRow()
    {

        var cut = Render<FlowCard>(p => p.Add(x => x.Item, Item()));

        Assert.NotEmpty(cut.FindAll(".cr"));
        Assert.Empty(cut.FindAll(".fc-card"));
    }

    // #13667 (board ActualChildBooked): the names stand under «booked», and the row's name says them too.
    [Theory]
    [InlineData(false, "you and Марко", "Марко")]
    [InlineData(true, "Марко", "Марко")]
    [InlineData(false, "you, Марко and Софія", "Марко,Софія")]
    [InlineData(true, "Марко and Софія", "Марко,Софія")]
    public void ABookingForAChild_NamesWhoIsIn(bool childOnly, string expected, string children)
    {
        var cut = Render(Item(bookingId: Guid.NewGuid()) with { BookedChildren = children.Split(','), BookedChildOnly = childOnly });

        Assert.Equal(expected, cut.Find(".cr-who").TextContent);
        Assert.Contains(expected, cut.Find(".cr").GetAttribute("aria-label"));
    }

    [Fact]
    public void APlainBooking_HasNoSecondLine()
    {
        Assert.Empty(Render(Item(bookingId: Guid.NewGuid())).FindAll(".cr-who"));
    }
}
