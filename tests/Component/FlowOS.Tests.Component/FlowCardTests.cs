using System.Globalization;
using System.Text.RegularExpressions;
using Bunit;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// CSS guard: TRC-FEED-VOCAB-001 / canon §0/§3 — a feed row is lines + tone: no card border, no
// box-shadow, no background fill. Rows are separated by a quiet alive hairline (::after).
// Render guard: element and booked state produce correct CSS classes.
public sealed class FlowCardTests : FlowOSTestContext
{
    // ── CSS guard ────────────────────────────────────────────────────────────

    [Fact]
    public void FlowCard_RootRule_IsBoxFree_NoBorderShadowOrFill()
    {
        var css = ReadFlowCardCss();
        var rule = ExtractRuleBlock(css, ".fc-card");

        Assert.DoesNotContain("border", rule);
        Assert.DoesNotContain("box-shadow", rule);
        Assert.DoesNotContain("background", rule);
        Assert.DoesNotContain("linear-gradient", rule);
    }

    [Fact]
    public void FlowCard_SeparatesRows_WithAnAliveHairline()
    {
        var css = ReadFlowCardCss();
        var rule = ExtractRuleBlock(css, ".fc-card::after");

        Assert.Contains("height: 1px", rule);
        Assert.Contains("var(--line)", rule);
    }

    // #3987 — a clickable row's hover state must stay box-free too: FlowCard.razor.css declares no
    // border-radius, so any background painted behind the row on hover rendered as a hard-cornered
    // rectangle, contradicting the same file's own "no fill" law (§0/§6). Hover has no dedicated rule
    // of its own left in the sheet — regressing this fix means the selector reappears somewhere.
    [Fact]
    public void FlowCard_ClickableHover_PaintsNoBackground()
    {
        var css = ReadFlowCardCss();

        Assert.DoesNotContain(".fc-card--clickable:hover {", css);
        Assert.DoesNotContain("take-lo", css);
    }

    // #3997 — #3987 removed the fill and left nothing else: the only surviving hover cue was a colour
    // shift on a 20px chevron, not perceptible at a glance. The row must still respond edge-to-edge, so
    // hover lights the row's OWN bottom-border line (the same mechanism the drum's «зараз» row uses) —
    // a line getting brighter, not a card gaining a background.
    //
    // #4047 — READ THIS TEST'S SCOPE BEFORE TRUSTING IT. It asserts the rule's TEXT, so it passed
    // while the rule rendered nothing: every belt this card renders in — FeedPage's .fd, and
    // FlowCalendar's .fcal-panel-body / .fcal-week — hides .fc-card::after and draws the row's line
    // itself. The rule below is kept for the supported non-belt case; what the SHIPPED feed does is
    // covered by FeedHoverLineTests (RequiresE2E), because only computed style on a hovered row can
    // tell "declared" from "rendered" apart.
    [Fact]
    public void FlowCard_ClickableHover_LightsTheRowsOwnBorderLine()
    {
        var css = ReadFlowCardCss();
        var rule = ExtractRuleBlock(css, ".fc-card--clickable:hover::after");

        Assert.Contains("width: 100%", rule);
        Assert.Contains("background: var(--take);", rule);
        Assert.Contains("var(--take-glow)", rule);
    }

    // #4053 (component-canon §1a) — the hover rule above is POINTER-ONLY, and a touch device gets the
    // same line from `:active` instead. Both halves are asserted here because either one alone is a
    // defect: an unguarded hover LATCHES on touch (the tapped row stays lit behind the detail sheet
    // and after it closes, a second row claiming to be «зараз»), and a guard with no press leaves a
    // tap with no feedback at all — which is the state 52 of this app's 62 hover-carrying stylesheets
    // were in when the ruling was made. The app-wide half of the rule is HoverGuardTests; this is the
    // one surface whose press is its own LINE rather than app.css's global `--key-press` plane.
    [Fact]
    public void FlowCard_ClickableHover_IsPointerGuarded_AndPairedWithAnIdenticalPress()
    {
        var css = ReadFlowCardCss();

        Assert.Matches(
            @"@media \(hover: hover\)\s*\{[^{}]*\.fc-card--clickable:hover::after",
            css);

        var press = ExtractRuleBlock(css, ".fc-card--clickable:active::after");
        var hover = ExtractRuleBlock(css, ".fc-card--clickable:hover::after");

        Assert.Equal(Normalise(hover), Normalise(press));

        static string Normalise(string block) =>
            string.Join(' ', block.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    // ── Render guard ─────────────────────────────────────────────────────────

    [Theory]
    [InlineData("wood", "fc-card--wood")]
    [InlineData("fire", "fc-card--fire")]
    [InlineData("earth", "fc-card--earth")]
    [InlineData("metal", "fc-card--metal")]
    [InlineData("water", "fc-card--water")]
    public void FlowCard_ElementItem_RendersElementClass(string element, string expectedClass)
    {
        var item = MakeItem(element: element);
        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, item)
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Single(cut.FindAll($".{expectedClass}"));
    }

    // #6598 — a service entry (client, order, product, page…) is not about a discipline, so it must not
    // glow a colour derived from its own text. The class projections (Slot/Booking) hard-code
    // AccentElement => null yet ARE disciplines and keep the derived stand-in, so the control below is what
    // makes the absence above it mean anything.
    private static readonly Regex ElementClass = new(@"fc-card--(wood|fire|earth|metal|water)", RegexOptions.Compiled);

    [Fact]
    public void FlowCard_ServiceEntryWithNoDiscipline_RendersNoElementClassAndNoAura()
    {
        var withDiscipline = Render<FlowCard>(p => p
            .Add(c => c.Item, MakeItem())        // class projection: AccentElement null, HasDiscipline default true
            .Add(c => c.OnOpen, EventCallback.Empty));
        var service = Render<FlowCard>(p => p
            .Add(c => c.Item, new TestServiceItem())
            .Add(c => c.OnOpen, EventCallback.Empty));

        // control: the class row still derives an element and paints an aura…
        Assert.Matches(ElementClass, withDiscipline.Markup);
        var auraMarkup = withDiscipline.Find(".fc-nebula").InnerHtml;
        // …the service entry derives none and draws strictly less (no aura layers).
        Assert.DoesNotMatch(ElementClass, service.Markup);
        Assert.Single(service.FindAll(".fc-card--default"));
        Assert.True(service.Find(".fc-nebula").InnerHtml.Length < auraMarkup.Length,
            "a discipline-less row must render less ambient markup than a discipline row");
    }

    [Fact]
    public void CalendarDayRow_WithNoDiscipline_DrawsLessAvatarAuraThanADisciplineRow()
    {
        var withDiscipline = Render<CalendarDayRow>(p => p.Add(c => c.Title, "Олена").Add(c => c.Initial, "О"));
        var service = Render<CalendarDayRow>(p => p
            .Add(c => c.Title, "admin").Add(c => c.Initial, "A").Add(c => c.HasDiscipline, false));

        Assert.True(service.Find(".cdr-av").InnerHtml.Length < withDiscipline.Find(".cdr-av").InnerHtml.Length,
            "a discipline-less day row must not carry the stand-in element's aura");
    }

    [Fact]
    public void FlowCard_RendersAmbientNebulaBehindTheAvatar()
    {
        var item = MakeItem(element: "wood");
        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, item)
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Single(cut.FindAll(".fc-nebula svg.fa-ambient"));
        Assert.Single(cut.FindAll(".fc-avatar svg"));
    }

    [Fact]
    public void FlowCard_BookedItem_RendersBookedClass()
    {
        var item = MakeItem(bookingId: Guid.NewGuid());
        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, item)
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Single(cut.FindAll(".fc-card--booked"));
        // Booking state is a text label on the right column (Smith 2026-07-09), not an avatar badge.
        Assert.Single(cut.FindAll(".fc-booked-label"));
        Assert.Empty(cut.FindAll(".fc-booked-badge"));
    }

    [Fact]
    public void FlowCard_DefaultItem_DerivesAnElementClass()
    {
        // Smith 2026-07-07: an item with no AccentElement no longer falls to the grey «--default»; it
        // derives a stable element from the class name so every avatar reads as a coloured discipline.
        var item = MakeItem();
        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, item)
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Empty(cut.FindAll(".fc-card--default"));
        Assert.Single(cut.FindAll(
            ".fc-card--wood, .fc-card--fire, .fc-card--water, .fc-card--earth, .fc-card--metal"));
    }

    // ── Capacity meter (#3342) ───────────────────────────────────────────────

    // The defect this file could not see: every test above asserts `.fc-dot` is NOT empty, and six dots
    // always render — so a meter with ZERO of them lit passed every one. The count that carries the
    // meaning is `.fc-dot--on`, and that is what these assert.
    [Theory]
    [InlineData(0, 16, 0)]   // nobody in — the only case that may read empty
    [InlineData(1, 16, 1)]   // the reported defect: round(6·1/16) = 0 drew this identically to 0/16
    [InlineData(2, 16, 1)]
    [InlineData(3, 16, 2)]
    [InlineData(8, 16, 3)]
    [InlineData(15, 16, 5)]  // nearly full is not full: the sixth dot belongs to «Заповнено»
    [InlineData(1, 100, 1)]  // one place of a hundred still lights one
    public void FlowCard_CapacityDots_LightOneAsSoonAsAnyoneIsIn_AndNeverAllSixBelowFull(
        int booked, int total, int expectedLit)
    {
        var item = MakeItem(capacityTotal: total, capacityBooked: booked);

        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, item)
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Equal(6, cut.FindAll(".fc-dot").Count);
        Assert.Equal(expectedLit, cut.FindAll(".fc-dot--on").Count);
    }

    [Fact]
    public void FlowCard_LowOccupancy_DoesNotRenderIdenticallyToAnEmptyClass()
    {
        // The bug stated as the reader sees it, not as the formula: these two rows MUST differ.
        var lit = Render<FlowCard>(p => p
            .Add(c => c.Item, MakeItem(capacityTotal: 16, capacityBooked: 1))
            .Add(c => c.OnOpen, EventCallback.Empty)).Find(".fc-cap").InnerHtml;
        var empty = Render<FlowCard>(p => p
            .Add(c => c.Item, MakeItem(capacityTotal: 16, capacityBooked: 0))
            .Add(c => c.OnOpen, EventCallback.Empty)).Find(".fc-cap").InnerHtml;

        Assert.NotEqual(empty, lit);
    }

    [Fact]
    public void FlowCard_CapacityBlock_CarriesBothChannels_DotsAndVisibleText()
    {
        // Canon Accessibility: colour is never the only signal — capacity has dots AND text. The count
        // used to exist only in the aria-label, which a sighted reader never hears.
        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, MakeItem(capacityTotal: 16, capacityBooked: 1))
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.NotEmpty(cut.FindAll(".fc-dot"));
        Assert.Equal("1/16", cut.Find(".fc-cap .fc-cap-count").TextContent.Trim());
        Assert.Contains("1", cut.Find(".fc-cap").GetAttribute("aria-label")!);
    }

    [Fact]
    public void FlowCard_FullClass_ShowsTheFullMark_WithNoDotsOrRatio()
    {
        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, MakeItem(capacityTotal: 16, capacityBooked: 16))
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Single(cut.FindAll(".fc-cap-full"));
        Assert.Empty(cut.FindAll(".fc-dot"));
        Assert.Empty(cut.FindAll(".fc-cap-count"));
    }

    [Fact]
    public void FlowCard_TotalOnly_ShowsTheSpotsCount_WithNoDots()
    {
        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, MakeItem(capacityTotal: 16, capacityBooked: null))
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Empty(cut.FindAll(".fc-dot"));
        Assert.Single(cut.FindAll(".fc-cap-count"));
    }

    // #5801 — Feed.Spots was a bare noun («місць») appended after the count regardless of value, so a
    // capacity-1 slot read «1 місць» instead of «1 місце». Now routed through ProfileMetaFormatter's
    // Slavic 3-form rule, matching #5738's fix for the same class of bug elsewhere.
    [Theory]
    [InlineData(1, "1 місце")]
    [InlineData(2, "2 місця")]
    [InlineData(5, "5 місць")]
    public void FlowCard_TotalOnly_UkrainianCulture_UsesTheCorrectPluralForm(int capacityTotal, string expected)
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("uk");

            var cut = Render<FlowCard>(p => p
                .Add(c => c.Item, MakeItem(capacityTotal: capacityTotal, capacityBooked: null))
                .Add(c => c.OnOpen, EventCallback.Empty));

            Assert.Equal(expected, cut.Find(".fc-cap-count").TextContent.Trim());
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    // ── A class that has ended (#3081, canon §6c) ────────────────────────────

    [Fact]
    public void FlowCard_EndedClass_ReadsAsPast_AndDropsTheOccupancy()
    {
        var item = MakeItem(startUtc: DateTimeOffset.UtcNow.AddHours(-3));

        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, item)
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Single(cut.FindAll(".fc-card--past"));
        Assert.Single(cut.FindAll(".fc-past-label"));
        // Replaced, not joined: «can I still get in» is not a question a finished class has.
        Assert.Empty(cut.FindAll(".fc-dot"));
        Assert.Empty(cut.FindAll(".fc-cap-full"));
        Assert.Empty(cut.FindAll(".fc-cap-count"));
    }

    [Fact]
    public void FlowCard_ClassInProgress_IsNotPast()
    {
        // The boundary is EndUtc, not the StartUtc the booking gates use. This item has begun — booking
        // is already refused on it — but it is the most present thing in the feed, not history.
        var item = MakeItem(startUtc: DateTimeOffset.UtcNow.AddMinutes(-30));

        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, item)
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Empty(cut.FindAll(".fc-card--past"));
        Assert.Empty(cut.FindAll(".fc-past-label"));
        Assert.NotEmpty(cut.FindAll(".fc-dot"));
    }

    [Fact]
    public void FlowCard_FutureClass_IsNotPast()
    {
        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, MakeItem())
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Empty(cut.FindAll(".fc-card--past"));
        Assert.Empty(cut.FindAll(".fc-past-label"));
    }

    [Fact]
    public void FlowCard_BookedEndedClass_ShowsThePastMark_NotTheBookedLabel()
    {
        // «Заброньовано» on a class that is over is a commitment in the wrong tense.
        var item = MakeItem(bookingId: Guid.NewGuid(), startUtc: DateTimeOffset.UtcNow.AddHours(-3));

        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, item)
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Single(cut.FindAll(".fc-past-label"));
        Assert.Empty(cut.FindAll(".fc-booked-label"));
    }

    [Fact]
    public void FlowCard_EndedClass_InStream_DropsThePastMark_ButKeepsTheTime()
    {
        // #3334 — a living-stream row (the client/student feed) never wears the past-mark: §6c is a
        // timeline-facet rule, so a finished class reads as ordinary and ages out unmarked. The mark
        // gone, the ordinary occupancy returns; and the row still says WHEN it was — a stream shows time,
        // it just does not build a lit axis out of it.
        var item = MakeItem(startUtc: DateTimeOffset.UtcNow.AddHours(-3));

        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, item)
            .Add(c => c.OnOpen, EventCallback.Empty)
            .Add(c => c.Stream, true));

        Assert.Empty(cut.FindAll(".fc-card--past"));
        Assert.Empty(cut.FindAll(".fc-past-label"));
        Assert.NotEmpty(cut.FindAll(".fc-rtime"));
        Assert.NotEmpty(cut.FindAll(".fc-dot"));
    }

    [Fact]
    public void FlowCard_BookedEndedClass_InStream_ShowsNeitherThePastMarkNorTheBookedLabel()
    {
        // #5598 — a Stream row (#3334) drops the past-MARK, but the booked-label gate was never
        // conditioned on _isPast at all: a student's own finished booking kept reading «У вас є запис»,
        // present tense, as if the seat were still ahead of them. Dropping the mark must not leave the
        // present-tense label as the only thing left standing.
        var item = MakeItem(bookingId: Guid.NewGuid(), startUtc: DateTimeOffset.UtcNow.AddHours(-3));

        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, item)
            .Add(c => c.OnOpen, EventCallback.Empty)
            .Add(c => c.Stream, true));

        Assert.Empty(cut.FindAll(".fc-past-label"));
        Assert.Empty(cut.FindAll(".fc-booked-label"));
    }

    [Fact]
    public void FlowCard_EndedClass_NotStream_StillShowsThePastMark()
    {
        // The scoping cuts both ways: outside the stream (the operational teacher/host facet), the mark
        // stays. Stream defaults false, so the plain ended-class case above already proves it — this
        // pins it explicitly against the Stream=false path so a future default flip cannot pass silently.
        var item = MakeItem(startUtc: DateTimeOffset.UtcNow.AddHours(-3));

        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, item)
            .Add(c => c.OnOpen, EventCallback.Empty)
            .Add(c => c.Stream, false));

        Assert.Single(cut.FindAll(".fc-card--past"));
        Assert.Single(cut.FindAll(".fc-past-label"));
    }

    // #5597 — a payment/debt/credit/rent-charge row's EndUtc is always in the past by construction (it is
    // a financial record's own completion/creation instant, not a class occurrence), and its status word
    // already lives in the eyebrow (StudioName). Such a row leaves SubjectIsEventInTime at its false
    // DEFAULT, so it never carries a mark meant for "did this happen" — a question it never asks. Note
    // the direction: this item overrides nothing, and that is what withholds the mark.
    [Fact]
    public void FlowCard_PastPaymentLikeItem_DeclaringNoEventSubject_ShowsNoPastMark_EvenThoughItIsPast()
    {
        var item = MakePaymentLikeItem(endUtc: DateTimeOffset.UtcNow.AddHours(-3));

        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, item)
            .Add(c => c.OnOpen, EventCallback.Empty));

        // Still "past" for time-display purposes (relative day etc.) — only the mark itself is withheld.
        Assert.Empty(cut.FindAll(".fc-past-label"));
    }

    // The control this assertion needs to mean anything: the SAME item shape, past by the same instant,
    // renders the mark as soon as it claims its subject is an event in time. Without it, "no mark" would
    // pass for a card that renders no mark under any circumstances (AGENTS.md → Evidence).
    [Fact]
    public void FlowCard_PastPaymentLikeItem_DeclaringAnEventSubject_ShowsThePastMark()
    {
        var item = MakePaymentLikeItem(endUtc: DateTimeOffset.UtcNow.AddHours(-3), subjectIsEventInTime: true);

        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, item)
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Single(cut.FindAll(".fc-past-label"));
    }

    // ── The scoped past marks (#3110, canon §6c) ────────────────────────────

    [Fact]
    public void FlowCard_BookedPast_Attended_ShowsPresentMark_NotPlainHappened()
    {
        var item = MakeItem(bookingId: Guid.NewGuid(), startUtc: DateTimeOffset.UtcNow.AddHours(-3),
            viewerMark: ViewerAttendanceMark.Attended);

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, item).Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Single(cut.FindAll(".fc-past-label--present"));
        Assert.Contains("Attended", cut.Markup);   // invariant test culture → EN
        Assert.DoesNotContain("Missed", cut.Markup);
    }

    [Fact]
    public void FlowCard_BookedPast_Missed_ShowsMissedMark()
    {
        var item = MakeItem(bookingId: Guid.NewGuid(), startUtc: DateTimeOffset.UtcNow.AddHours(-3),
            viewerMark: ViewerAttendanceMark.Missed);

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, item).Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Single(cut.FindAll(".fc-past-label--missed"));
        Assert.Contains("Missed", cut.Markup);
    }

    // The DoD's distinct-case guard: an ended-but-never-sealed booked class carries NO verdict (Unknown),
    // so it must read «Відбулося», never «Пропущено». A class nobody marked cannot report a miss.
    [Fact]
    public void FlowCard_BookedPast_NeverSealed_ReadsHappened_NeverMissed()
    {
        var item = MakeItem(bookingId: Guid.NewGuid(), startUtc: DateTimeOffset.UtcNow.AddHours(-3),
            viewerMark: ViewerAttendanceMark.Unknown);

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, item).Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Single(cut.FindAll(".fc-past-label"));
        Assert.Empty(cut.FindAll(".fc-past-label--missed"));
        Assert.Empty(cut.FindAll(".fc-past-label--present"));
        Assert.Contains("Finished", cut.Markup);
    }

    [Fact]
    public void FlowCard_RunPast_ShowsAttendanceCount()
    {
        // A class the viewer RAN — the one case the count is their business (§6c).
        var item = MakeItem(startUtc: DateTimeOffset.UtcNow.AddHours(-3), runCount: 4);

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, item).Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Single(cut.FindAll(".fc-past-label--count"));
        Assert.Contains("4", cut.FindAll(".fc-past-label--count")[0].TextContent);
    }

    [Fact]
    public void FlowCard_FutureClass_CarriesNoPastMark_EvenWithAVerdictSet()
    {
        // The verdict only renders on a PAST row. A future/present class ignores it entirely.
        var item = MakeItem(startUtc: DateTimeOffset.UtcNow.AddHours(1), viewerMark: ViewerAttendanceMark.Attended, runCount: 9);

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, item).Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Empty(cut.FindAll(".fc-past-label"));
        Assert.NotEmpty(cut.FindAll(".fc-dot"));
    }

    // ── The payment mark (#5622) — orthogonal to booked/past, one case per state ───────────────

    [Fact]
    public void FlowCard_PaymentNone_RendersNoMark()
    {
        // Covers both "not booked" and "booked for a free class" — the owner ruling was that
        // absence is more honest than a false «Оплачено» for something that cost nothing.
        var item = MakeItem(bookingId: Guid.NewGuid(), paymentMark: BookingPaymentMark.None);

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, item).Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Empty(cut.FindAll(".fc-payment-label"));
    }

    [Fact]
    public void FlowCard_PaymentPaid_ShowsPaidMark()
    {
        var item = MakeItem(bookingId: Guid.NewGuid(), paymentMark: BookingPaymentMark.Paid);

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, item).Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Single(cut.FindAll(".fc-payment-label--paid"));
        Assert.Contains("Paid", cut.FindAll(".fc-payment-label--paid")[0].TextContent);
    }

    [Fact]
    public void FlowCard_PaymentAwaiting_ShowsAwaitingMark()
    {
        var item = MakeItem(bookingId: Guid.NewGuid(), paymentMark: BookingPaymentMark.AwaitingPayment);

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, item).Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Single(cut.FindAll(".fc-payment-label--awaiting"));
        Assert.Contains("Awaiting payment", cut.FindAll(".fc-payment-label--awaiting")[0].TextContent);
    }

    [Fact]
    public void FlowCard_PaymentMembership_ShowsMembershipMark()
    {
        var item = MakeItem(bookingId: Guid.NewGuid(), paymentMark: BookingPaymentMark.Membership);

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, item).Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Single(cut.FindAll(".fc-payment-label--membership"));
        Assert.Contains("Membership", cut.FindAll(".fc-payment-label--membership")[0].TextContent);
    }

    [Fact]
    public void FlowCard_PaymentRefunded_ShowsRefundedMark()
    {
        var item = MakeItem(bookingId: Guid.NewGuid(), paymentMark: BookingPaymentMark.Refunded);

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, item).Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Single(cut.FindAll(".fc-payment-label--refunded"));
        Assert.Contains("Refunded", cut.FindAll(".fc-payment-label--refunded")[0].TextContent);
    }

    // The mark is orthogonal to the past/booked split — it must survive on a PAST row too (a refund can
    // land on a class already attended), unlike fc-booked-label which is deliberately suppressed there.
    [Fact]
    public void FlowCard_PaymentMark_SurvivesOnAPastRow()
    {
        var item = MakeItem(bookingId: Guid.NewGuid(), startUtc: DateTimeOffset.UtcNow.AddHours(-3),
            paymentMark: BookingPaymentMark.Refunded);

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, item).Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Single(cut.FindAll(".fc-past-label"));
        Assert.Empty(cut.FindAll(".fc-booked-label"));
        Assert.Single(cut.FindAll(".fc-payment-label--refunded"));
    }

    // #5765 — owner ruling: the one exception to the orthogonality above. A class that has already ended
    // with payment still outstanding stops repeating «Очікує оплату» forever; the past mark alone answers
    // for the row. Paid/Membership/Refunded are untouched (asserted above and below).
    [Fact]
    public void FlowCard_PaymentAwaiting_IsSupersededByThePastMark()
    {
        var item = MakeItem(bookingId: Guid.NewGuid(), startUtc: DateTimeOffset.UtcNow.AddHours(-3),
            paymentMark: BookingPaymentMark.AwaitingPayment);

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, item).Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Single(cut.FindAll(".fc-past-label"));
        Assert.Empty(cut.FindAll(".fc-payment-label"));
    }

    // The other three states keep #5622's original orthogonality on a past row — only AwaitingPayment
    // is superseded. Paid and Membership are the two not already covered by the Refunded test above.
    [Theory]
    [InlineData(BookingPaymentMark.Paid, "fc-payment-label--paid")]
    [InlineData(BookingPaymentMark.Membership, "fc-payment-label--membership")]
    public void FlowCard_PaymentMark_OtherStates_SurviveOnAPastRow(BookingPaymentMark mark, string cssClass)
    {
        var item = MakeItem(bookingId: Guid.NewGuid(), startUtc: DateTimeOffset.UtcNow.AddHours(-3),
            paymentMark: mark);

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, item).Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Single(cut.FindAll(".fc-past-label"));
        Assert.Single(cut.FindAll($".{cssClass}"));
    }

    [Fact]
    public void FlowCard_PastMark_IsCarriedBySaturation_NeverByOpacity()
    {
        // The load-bearing half of §6c. The drum spends opacity on scroll DISTANCE (fc-depth-N, and the
        // belt's scroll-timeline), so marking time with opacity would render a finished class at the
        // scrollport centre BRIGHTER than tomorrow's at the rim — the mark would invert exactly where
        // the reader is looking. This asserts the channel, not the appearance: a later tuning pass may
        // change the grayscale amount, but reaching for opacity here is the defect.
        var rule = ExtractRuleBlock(ReadFlowCardCss(), ".fc-card--past .fc-avatar");

        Assert.Contains("grayscale", rule);
        Assert.DoesNotContain("opacity", rule);
    }

    // ── Teacher aura + photo (#1987) ─────────────────────────────────────────

    [Fact]
    public void FlowCard_WithAccentElement_LightsAvatarAura()
    {
        // The nebula aura gradient (id "nbo-…") only renders when FlowAvatar has an element → _hasAura.
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, MakeItem(element: "fire")));
        Assert.Contains("nbo-", cut.Markup);
    }

    [Fact]
    public void FlowCard_WithoutAccentElement_DerivesAura()
    {
        // With no AccentElement the element is derived from the class name (Smith 2026-07-07), so the
        // nebula aura still renders — the avatar is never grey.
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, MakeItem()));
        Assert.Contains("nbo-", cut.Markup);
    }

    // #6139 — the row's own accent (fc-card--<element> + the ambient .fc-nebula field) is the CLASS's
    // discipline; the AVATAR's own nebula (avatar-nebula-ring.md) is the TEACHER's — two different
    // subjects that must render two different colours when a row supplies both.
    [Fact]
    public void FlowCard_InstructorElementDiffersFromAccentElement_RowAndAvatarColourIndependently()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, MakeItem(element: "fire", instructorElement: "water")));

        Assert.Contains("fc-card--fire", cut.Find(".fc-card").ClassList);

        var ambientField = cut.Find(".fc-nebula");
        Assert.Contains("var(--fire)", ambientField.InnerHtml);
        Assert.DoesNotContain("var(--water)", ambientField.InnerHtml);

        var avatarCore = cut.Find(".fc-avatar");
        Assert.Contains("var(--water)", avatarCore.InnerHtml);
        Assert.DoesNotContain("var(--fire)", avatarCore.InnerHtml);
    }

    // When a source has not been wired for the teacher's own aura yet (InstructorElement null), the
    // avatar falls back to today's behaviour — the row's own element — rather than rendering neutral.
    [Fact]
    public void FlowCard_WithoutInstructorElement_AvatarFallsBackToAccentElement()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, MakeItem(element: "wood")));

        var avatarCore = cut.Find(".fc-avatar");
        Assert.Contains("var(--wood)", avatarCore.InnerHtml);
    }

    // #2097 focus = the person; layout Smith 2026-07-09: left column stacks studio (eyebrow) → teacher
    // (essence, fc-title) → practice name (detail, fc-practice).
    [Fact]
    public void FlowCard_WithInstructor_StacksStudioTeacherPractice()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, MakeItem()));

        Assert.Equal("My Studio", cut.Find(".fc-studio").TextContent.Trim());   // studio = eyebrow (top)
        Assert.Equal("Олена", cut.Find(".fc-title").TextContent.Trim());        // teacher = essence
        Assert.Contains("Yoga Flow", cut.Find(".fc-practice").TextContent);     // practice = detail (below)
    }

    // No named instructor → the class title takes the essence line, studio alone as context.
    [Fact]
    public void FlowCard_WithoutInstructor_EssenceIsTheClass()
    {
        var noTeacher = new TestEventItem(Guid.NewGuid(), "Open Studio Practice",
            DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(2),
            "My Studio", null, 6, 2, null, InstructorNameValue: null, InstructorPhotoRef: null, ViewerAttendanceMark.Unknown, null);
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, noTeacher));

        Assert.Equal("Open Studio Practice", cut.Find(".fc-title").TextContent.Trim());
        Assert.Equal("My Studio", cut.Find(".fc-studio").TextContent.Trim());
    }

    // #2417 — NewStudentFeedItem shape: InstructorName set, Title empty. Must not render a second
    // fc-practice-name line duplicating the essence (the bug the empty-Title fix corrects).
    [Fact]
    public void FlowCard_WithEmptyTitle_TeacherEssenceOnly_NoDuplicatePracticeLine()
    {
        var item = new TestEventItem(Guid.NewGuid(), "", DateTimeOffset.UtcNow.AddHours(1),
            DateTimeOffset.UtcNow.AddHours(2), "My Studio", null, 0, null, null, "Марія К.", null, ViewerAttendanceMark.Unknown, null);
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, item));

        Assert.Equal("Марія К.", cut.Find(".fc-title").TextContent.Trim());
        Assert.Empty(cut.FindAll(".fc-practice-name"));
    }

    // aria-label must use the computed essence (falls back through InstructorName), not raw Item.Title —
    // an empty Title would otherwise leave the aria-label truncated to "Open detail ".
    [Fact]
    public void FlowCard_AriaLabel_UsesEssence_NotRawTitle()
    {
        var item = new TestEventItem(Guid.NewGuid(), "", DateTimeOffset.UtcNow.AddHours(1),
            DateTimeOffset.UtcNow.AddHours(2), "My Studio", null, 0, null, null, "Марія К.", null, ViewerAttendanceMark.Unknown, null);
        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, item)
            .Add(c => c.OnOpen, () => { }));

        var aria = cut.Find("[role=button]").GetAttribute("aria-label");
        Assert.Contains("Марія К.", aria);
    }

    [Fact]
    public void FlowCard_WithInstructorPhoto_ForwardsMediaUrlToAvatar()
    {
        // FlowCard builds the /media/{ref} URL from the raw avatar ref and forwards it as the avatar photo.
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, MakeItem(photoRef: "avatars/teacher-7.jpg")));
        Assert.Contains("/media/avatars/teacher-7.jpg", cut.Markup);
    }

    // #1943 — "one item, one action", and the WHOLE row is that action (Smith 2026-07-09): the card
    // root is the single button (hover/focus on the whole item), the chevron is decorative, not a button.
    [Fact]
    public void FlowCard_WholeRowIsTheSingleAction()
    {
        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, MakeItem())
            .Add(c => c.OnOpen, () => { }));

        var actions = cut.FindAll("[role=button]");
        Assert.Single(actions);
        Assert.Contains("fc-card--clickable", actions[0].GetAttribute("class"));
        Assert.Empty(cut.FindAll("button"));   // the chevron is decorative, not its own button
    }

    // With no OnOpen handler the row is non-interactive — an article, not a button.
    [Fact]
    public void FlowCard_WithoutHandler_IsNotAButton()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, MakeItem()));
        Assert.Empty(cut.FindAll("[role=button]"));
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    // ── Read-only rows and old rows (#2506, both caught by live verification) ────────────────

    // The chevron is the row's "this opens something" affordance. It used to render unconditionally,
    // which was invisible while every feed supplied an OnOpen — the first read-only cell («Досягнення»)
    // showed rows advertising a drill-in that did nothing when tapped.
    [Fact]
    public void FlowCard_WithNoOnOpen_ShowsNoChevron_BecauseItOpensNothing()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, MakeItem()));

        Assert.Empty(cut.FindAll(".fc-open"));
        Assert.Equal("article", cut.Find(".fc-card").GetAttribute("role"));
    }

    [Fact]
    public void FlowCard_WithOnOpen_KeepsTheChevron()
    {
        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, MakeItem())
            .Add(c => c.OnOpen, EventCallback.Factory.Create(this, () => { })));

        Assert.Single(cut.FindAll(".fc-open"));
        Assert.Equal("button", cut.Find(".fc-card").GetAttribute("role"));
    }

    // Outside the ±week of relative words, the day used to render as NOTHING — so in the 90-day backward
    // cells («Оплати» #2479, «Досягнення» #2506) a row from last month showed a bare "03:03" and read as
    // if it happened today. The fallback must be an absolute date, never an empty string.
    [Fact]
    public void FlowCard_AnOldRow_StillSaysWhen_RatherThanShowingATimeWithNoDay()
    {
        // #3426 — pin the culture rather than asserting against whatever the process happens to
        // start with (matches AccountMenuActivationRowTests/DockGuideKeyLocalizationTests/
        // FlowLanguageSwitcherTests in this file's own project): the assertion formats the expected
        // string with CurrentUICulture too, so it is only tautological when both sides observe the
        // SAME ambient culture — which does not hold on a CI node whose OS locale differs from this
        // dev host's, and produced a real cross-host failure (different month-name alphabet).
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("en");

            var lastMonth = DateTimeOffset.UtcNow.AddDays(-30);
            var cut = Render<FlowCard>(p => p.Add(c => c.Item, MakeItem(startUtc: lastMonth)));

            var when = cut.Find(".fc-rwhen").TextContent.Trim();
            Assert.NotEmpty(when);
            // #3463-adjacent (found live, not this task's own scope) — FlowCard renders via StudioTime,
            // a FIXED Europe/Kyiv zone by owner ruling (StudioTime.cs), never the process's own zone. The
            // old assertion used .ToLocalTime() — the TEST RUNNER's zone — so whenever "now" fell within
            // Kyiv's UTC offset of midnight, the two zones disagreed on the calendar date and this failed
            // with an exact one-day-off mismatch ("1 Jul" vs "2 Jul"), intermittently, depending on what
            // wall-clock moment CI happened to run. Assert against the SAME StudioTime the component
            // resolves (registered in FlowOSTestContext), not a second, divergent notion of "local".
            var studioTime = Services.GetRequiredService<FlowOS.Web.Scheduling.StudioTime>();
            Assert.Equal(studioTime.ToDisplay(lastMonth).DateTime.ToString("d MMM", CultureInfo.CurrentUICulture), when);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    // #2512 — an item may legitimately have NO time (a product carries no timestamp anywhere), and the row
    // must then show none rather than a fabricated clock. "03:39" on a T-shirt is a lie, not a format.
    [Fact]
    public void FlowCard_AnItemWithNoTime_RendersNoTimeAndNoDay()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, new TimelessItem()));

        Assert.Empty(cut.FindAll(".fc-rtime"));
        Assert.Empty(cut.FindAll(".fc-rwhen"));
        Assert.Contains("Studio T-shirt", cut.Markup);
    }

    [Fact]
    public void FlowCard_AnItemWithATime_StillRendersIt()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, MakeItem()));

        Assert.Single(cut.FindAll(".fc-rtime"));
    }

    // #5260 — the «сьогодні/завтра» label used to compare a slot's studio day against `DateTime.Today`,
    // the PROCESS clock, not the studio's. On a real host the two agree almost always (three hours a day
    // in the container, never on a dev machine in Kyiv), so a test tied to the real wall clock would be
    // green all afternoon while the defect shipped — same trap as #5253's WeekGrid regression. Fixing the
    // studio clock to an arbitrary instant far from the real "today" makes the bug fail LOUDLY: with the
    // old code, comparing against real `DateTime.Today` puts the item hundreds of days away, so it would
    // render an absolute date instead of «сьогодні».
    [Fact]
    public void FlowCard_ADateThatIsStudioTodayOnly_StillSaysToday()
    {
        var studioMidnightPassed = new DateTimeOffset(2027, 1, 14, 22, 30, 0, TimeSpan.Zero); // 00:30 Kyiv, Jan 15
        var studioClock = new FlowOS.Web.Scheduling.StudioTime(
            new ConfigurationBuilder().Build(), new FixedClock(studioMidnightPassed));

        // Last registration wins, so this replaces the suite-wide StudioTime for this test only.
        Services.AddSingleton(studioClock);

        var startUtc = studioClock.FromWallClock(new DateTime(2027, 1, 15, 10, 0, 0));
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, MakeItem(startUtc: startUtc)));

        var localizer = Services.GetRequiredService<IStringLocalizer<PublicResource>>();
        Assert.Equal(localizer["Feed.RelToday"].Value, cut.Find(".fc-rwhen").TextContent.Trim());
    }

    private sealed record TimelessItem : IEventFeedItem
    {
        Guid IFeedItem.Id { get; } = Guid.NewGuid();
        string IFeedItem.Title => "Studio T-shirt";
        DateTimeOffset IFeedItem.FeedTime => DateTimeOffset.UnixEpoch;
        string? IFeedItem.AccentElement => null;
        FeedItemKind IFeedItem.Kind => FeedItemKind.Other;
        bool IFeedItem.HasTime => false;
        DateTimeOffset IEventFeedItem.StartUtc => DateTimeOffset.UnixEpoch;
        DateTimeOffset IEventFeedItem.EndUtc => DateTimeOffset.UnixEpoch;
        string? IEventFeedItem.InstructorName => null;
        string? IEventFeedItem.InstructorPhotoUrl => null;
        string IEventFeedItem.StudioName => "Merch";
        string? IEventFeedItem.Location => "₴300 · 5 in stock";
        int IEventFeedItem.CapacityTotal => 0;
        int? IEventFeedItem.CapacityBooked => null;
        Guid? IEventFeedItem.BookingId => null;
    }

    private static TestEventItem MakeItem(
        string? element = null, Guid? bookingId = null, string? photoRef = null, DateTimeOffset? startUtc = null,
        ViewerAttendanceMark viewerMark = ViewerAttendanceMark.Unknown, int? runCount = null,
        int capacityTotal = 6, int? capacityBooked = 2,
        BookingPaymentMark paymentMark = BookingPaymentMark.None, string? instructorElement = null) =>
        new(Guid.NewGuid(), "Yoga Flow", startUtc ?? DateTimeOffset.UtcNow.AddHours(1),
            (startUtc ?? DateTimeOffset.UtcNow.AddHours(1)).AddHours(1), "My Studio", element,
            capacityTotal, capacityBooked, bookingId, "Олена", photoRef,
            viewerMark, runCount, paymentMark, instructorElement);

    // #5597 — Kind=Payment, EndUtc always in the past (mirrors PaymentFeedItem/DebtFeedItem/CreditFeedItem/
    // RentChargeFeedItem's own shape: a financial record's completion/creation instant, never a class
    // occurrence's own end time), SubjectIsEventInTime overridable so both the false default and the opt-in
    // can be pinned against one item shape.
    private static TestPaymentLikeItem MakePaymentLikeItem(DateTimeOffset endUtc, bool subjectIsEventInTime = false) =>
        new(Guid.NewGuid(), "Оплачено", endUtc, subjectIsEventInTime);

    private sealed record TestPaymentLikeItem(Guid Id, string StudioNameValue, DateTimeOffset EndUtcValue, bool SubjectIsEventInTimeValue)
        : IEventFeedItem
    {
        string IFeedItem.Title => "Йога-фло";
        DateTimeOffset IFeedItem.FeedTime => EndUtcValue;
        string? IFeedItem.AccentElement => null;
        FeedItemKind IFeedItem.Kind => FeedItemKind.Payment;
        DateTimeOffset IEventFeedItem.StartUtc => EndUtcValue;
        DateTimeOffset IEventFeedItem.EndUtc => EndUtcValue;
        string? IEventFeedItem.InstructorName => null;
        string? IEventFeedItem.InstructorPhotoUrl => null;
        string IEventFeedItem.StudioName => StudioNameValue;
        string? IEventFeedItem.Location => null;
        int IEventFeedItem.CapacityTotal => 0;
        int? IEventFeedItem.CapacityBooked => null;
        Guid? IEventFeedItem.BookingId => null;
        bool IEventFeedItem.SubjectIsEventInTime => SubjectIsEventInTimeValue;
    }

    // #6598 — stands in for a service entry (client/order/product/page): no discipline of its own.
    private sealed record TestServiceItem() : IEventFeedItem
    {
        string IFeedItem.Title => "admin";
        DateTimeOffset IFeedItem.FeedTime => DateTimeOffset.UtcNow;
        string? IFeedItem.AccentElement => null;
        FeedItemKind IFeedItem.Kind => FeedItemKind.Student;
        Guid IFeedItem.Id => Guid.NewGuid();
        bool IEventFeedItem.HasDiscipline => false;
        DateTimeOffset IEventFeedItem.StartUtc => DateTimeOffset.UtcNow;
        DateTimeOffset IEventFeedItem.EndUtc => DateTimeOffset.UtcNow;
        string? IEventFeedItem.InstructorName => null;
        string? IEventFeedItem.InstructorPhotoUrl => null;
        string IEventFeedItem.StudioName => "Клієнти";
        string? IEventFeedItem.Location => null;
        int IEventFeedItem.CapacityTotal => 0;
        int? IEventFeedItem.CapacityBooked => null;
        Guid? IEventFeedItem.BookingId => null;
    }

    private sealed record TestEventItem(
        Guid Id, string Title,
        DateTimeOffset StartUtc, DateTimeOffset EndUtc,
        string StudioName, string? DisciplineElement,
        int CapacityTotal, int? CapacityBooked,
        Guid? BookingId, string? InstructorNameValue, string? InstructorPhotoRef,
        ViewerAttendanceMark ViewerMark, int? RunCount,
        BookingPaymentMark PaymentMarkValue = BookingPaymentMark.None,
        string? InstructorElementValue = null) : IEventFeedItem
    {
        // #5597 — this double stands in for a CLASS row, the one subject the past-mark is for.
        bool IEventFeedItem.SubjectIsEventInTime => true;

        DateTimeOffset IFeedItem.FeedTime => StartUtc;
        string? IFeedItem.AccentElement => DisciplineElement;
        string? IFeedItem.InstructorElement => InstructorElementValue;
        FeedItemKind IFeedItem.Kind => FeedItemKind.Schedule;
        string? IEventFeedItem.InstructorName => InstructorNameValue;
        string? IEventFeedItem.InstructorPhotoUrl => InstructorPhotoRef;
        string? IEventFeedItem.Location => null;
        ViewerAttendanceMark IEventFeedItem.ViewerPastMark => ViewerMark;
        int? IEventFeedItem.RunAttendedCount => RunCount;
        BookingPaymentMark IEventFeedItem.PaymentMark => PaymentMarkValue;
    }

    private static string ReadFlowCardCss()
    {
        var path = Path.Combine(FindRepoRoot(),
            "src", "Web", "FlowOS.Web", "Components", "Shared", "FlowCard.razor.css");
        Assert.True(File.Exists(path), $"FlowCard.razor.css not found at {path}");
        return File.ReadAllText(path);
    }

    private static string ExtractRuleBlock(string css, string selector)
    {
        var match = Regex.Match(css, Regex.Escape(selector) + @"\s*\{(?<body>[^}]*)\}");
        Assert.True(match.Success, $"CSS rule '{selector}' not found in FlowCard.razor.css");
        return match.Groups["body"].Value;
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;
            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }
        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
