using System.Globalization;
using System.Text.RegularExpressions;
using Bunit;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// CSS guard: TRC-FEED-VOCAB-001 / canon §0/§3 — a feed row is lines + tone: no card border, no
// box-shadow, no background fill. Rows are separated by a quiet alive hairline (::after).
// Render guard: element and booked state produce correct CSS classes.
public sealed class FlowCardTests : FlowOSTestContext
{
    // ── CSS guard ────────────────────────────────────────────────────────────

    [Fact]
    public void FlowCard_RootRule_IsBoxFree_NoShadowOrFill()
    {
        var css = ReadFlowCardCss();
        var rule = ExtractRuleBlock(css, ".fc-card");

        Assert.DoesNotContain("box-shadow", rule);
        Assert.DoesNotContain("background", rule);
        Assert.DoesNotContain("linear-gradient", rule);
    }

    // #8757 — the ListRow board draws ONE flat line under a row. The gradient ::after, the ambient nebula
    // and the chevron are gone, and none of them may come back as a pseudo-element or a second line.
    [Fact]
    public void FlowCard_SeparatesRows_WithOneFlatBottomBorder()
    {
        var css = ReadFlowCardCss();
        var rule = ExtractRuleBlock(css, ".fc-card");

        Assert.Contains("border-bottom: 1px solid", rule);
        Assert.DoesNotContain("::after", css);
        Assert.DoesNotContain("fc-nebula", css);
        Assert.DoesNotContain("fc-open", css);
        Assert.DoesNotContain("linear-gradient", css);
    }

    // #3987 — a clickable row's hover state must stay box-free: no background plane behind a row with no
    // border-radius. #8757 — and no glow either: hover only recolours the row's own flat line.
    [Fact]
    public void FlowCard_ClickableHover_PaintsNoBackground_NoGlow()
    {
        var css = ReadFlowCardCss();
        var hover = ExtractRuleBlock(css, ".fc-card--clickable:hover");

        Assert.DoesNotContain("background", hover);
        Assert.DoesNotContain("box-shadow", hover);
        Assert.Contains("border-bottom-color: var(--take)", hover);
        Assert.DoesNotContain("take-lo", css);
    }

    // #4053 (component-canon §1a) — the hover rule is POINTER-ONLY, and a touch device gets the same
    // signal from `:active` instead. Both halves are asserted because either one alone is a defect: an
    // unguarded hover LATCHES on touch, and a guard with no press leaves a tap with no feedback at all.
    [Fact]
    public void FlowCard_ClickableHover_IsPointerGuarded_AndPairedWithAnIdenticalPress()
    {
        var css = ReadFlowCardCss();

        Assert.Matches(
            @"@media \(hover: hover\)\s*\{[^{}]*\.fc-card--clickable:hover\s*\{",
            css);

        var press = ExtractRuleBlock(css, ".fc-card--clickable:active");
        var hover = ExtractRuleBlock(css, ".fc-card--clickable:hover");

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
        var auraMarkup = withDiscipline.Find(".fc-avatar").InnerHtml;
        // …the service entry derives none and draws strictly less (no aura layers).
        Assert.DoesNotMatch(ElementClass, service.Markup);
        Assert.Single(service.FindAll(".fc-card--default"));
        Assert.True(service.Find(".fc-avatar").InnerHtml.Length < auraMarkup.Length,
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
    public void FlowCard_RendersNoAmbientNebula_OnlyTheAvatar()
    {
        var item = MakeItem(element: "wood");
        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, item)
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Empty(cut.FindAll(".fc-nebula"));
        Assert.Empty(cut.FindAll("svg.fa-ambient"));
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

    // ── A class that has ended (#3081, canon §6c) ────────────────────────────

    [Fact]
    public void FlowCard_FutureClass_IsNotPast()
    {
        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, MakeItem())
            .Add(c => c.OnOpen, EventCallback.Empty));

        Assert.Empty(cut.FindAll(".fc-card--past"));
        Assert.Empty(cut.FindAll(".fc-past-label"));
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

    // ── The scoped past marks (#3110, canon §6c) ────────────────────────────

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

    // #6139 — the row's own accent (fc-card--<element>; the ambient field is gone, #8757) is the CLASS's
    // discipline; the AVATAR's own nebula (avatar-nebula-ring.md) is the TEACHER's — two different
    // subjects that must render two different colours when a row supplies both.
    [Fact]
    public void FlowCard_InstructorElementDiffersFromAccentElement_RowAndAvatarColourIndependently()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, MakeItem(element: "fire", instructorElement: "water")));

        Assert.Contains("fc-card--fire", cut.Find(".fc-card").ClassList);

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
    public void FlowCard_WithNoOnOpen_IsNotClickable_BecauseItOpensNothing()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, MakeItem()));

        Assert.Empty(cut.FindAll(".fc-card--clickable"));
        Assert.Equal("article", cut.Find(".fc-card").GetAttribute("role"));
    }

    [Fact]
    public void FlowCard_WithOnOpen_IsAButton_AndDrawsNoChevron()
    {
        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, MakeItem())
            .Add(c => c.OnOpen, EventCallback.Factory.Create(this, () => { })));

        Assert.Single(cut.FindAll(".fc-card--clickable"));
        Assert.Equal("button", cut.Find(".fc-card").GetAttribute("role"));
    }

    // #6862 — the relative-day word under the time is gone from every row (owner ruling 2026-10-02): the day
    // divider is the only place a date appears. Old, today and future rows alike carry the time and no day.
    [Theory]
    [InlineData(-30)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void FlowCard_ARow_ShowsTheTimeAndNoDayWord(int daysFromNow)
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, MakeItem(startUtc: DateTimeOffset.UtcNow.AddDays(daysFromNow))));

        Assert.Single(cut.FindAll(".fc-rtime"));
        Assert.Empty(cut.FindAll(".fc-rwhen"));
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
        DateTimeOffset IFeedItem.FeedTime => StartUtc;
        string? IFeedItem.AccentElement => DisciplineElement;
        string? IFeedItem.InstructorElement => InstructorElementValue;
        // #10828 — a timed class is the class row (FlowClassRow); this double stands in for any other timed card row.
        FeedItemKind IFeedItem.Kind => FeedItemKind.Other;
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
