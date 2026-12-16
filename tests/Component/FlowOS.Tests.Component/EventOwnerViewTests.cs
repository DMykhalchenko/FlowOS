// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using FlowOS.Modules.Platform.Domain.Places;
using Xunit;

namespace FlowOS.Tests.Component;

// Boards EventOwnerLeads and EventOwnerBooked (DEC-377 / #8350): the host sees ONE detail — leading her own class, the leader's set (the booked list with the students' notes) united with the space's (the sum);
// booked on a class someone else leads, the space's view with her own booking on top.
public sealed class EventOwnerViewTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Start = DateTimeOffset.UtcNow.AddDays(3);

    private static ClassRosterRow Row(string name, BookingPaymentMark pay, bool first = false, string? note = null, long paid = 0)
        => new(Guid.NewGuid(), Guid.NewGuid(), name, first, "Confirmed", note, pay, null, paid);

    private static ClassRosterView Roster(IReadOnlyList<ClassRosterRow> rows, int queued = 0, long? sum = 270000)
        => new(ClassRosterRole.LeaderAndSpace, 12, rows.Count, queued, rows.Count(r => r.Payment == BookingPaymentMark.Paid), rows.Count(r => r.Payment == BookingPaymentMark.Membership),
            rows.Count(r => r.Payment == BookingPaymentMark.AwaitingPayment), sum, rows,
            [.. Enumerable.Range(1, queued).Select(i => new ClassRosterQueueRow(i, Guid.NewGuid(), $"Черга {i}"))]);

    private IRenderedComponent<EventOwnerView> DrawBooked(ClassRosterView roster, Guid ownBooking, bool canCancel = true, EventCallback? onCancel = null)
        => Render<EventOwnerView>(p => p
            .Add(c => c.Title, "Вечірня віньяса")
            .Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddHours(1))
            .Add(c => c.SpaceName, "Простір Дихання").Add(c => c.HallName, "Світлий зал")
            .Add(c => c.LeaderName, "Марія Бондар")
            .Add(c => c.YouLead, false)
            .Add(c => c.OwnBookingId, ownBooking).Add(c => c.CanCancelOwn, canCancel).Add(c => c.OnCancelOwn, onCancel ?? EventCallback.Empty)
            .Add(c => c.Roster, roster)
            .Add(c => c.OnAdd, EventCallback.Empty));

    private IRenderedComponent<EventOwnerView> Draw(ClassRosterView roster, bool canAdd = false, EventCallback<Guid>? onWrite = null)
        => Render<EventOwnerView>(p => p
            .Add(c => c.OnWrite, onWrite ?? default)
            .Add(c => c.Title, "Вечірня віньяса")
            .Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddHours(1))
            .Add(c => c.SpaceName, "Простір Дихання").Add(c => c.HallName, "Світлий зал")
            .Add(c => c.LeaderName, "Олена Коваль")
            .Add(c => c.Roster, roster)
            .Add(c => c.CanAdd, canAdd)
            .Add(c => c.OnAdd, EventCallback.Empty));

    // #11644 (D52-S8) — the key «Поділитися» ends the head line only when the host offers it, and pressing it reaches the host's handler; «Скопійовано» replaces the word while it is shown.
    [Fact]
    public void TheShareKey_IsDrawnOnlyWhenOffered_AndPressingItCallsTheHost()
    {
        var pressed = 0;
        var roster = Roster([]);

        var without = Draw(roster);
        Assert.Empty(without.FindAll(".eov-share"));

        var cut = Render<EventOwnerView>(p => p
            .Add(c => c.Title, "Вечірня віньяса")
            .Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddHours(1))
            .Add(c => c.LeaderName, "Олена Коваль")
            .Add(c => c.Roster, roster)
            .Add(c => c.OnAdd, EventCallback.Empty)
            .Add(c => c.CanShare, true)
            .Add(c => c.OnShare, EventCallback.Factory.Create(this, () => pressed++)));

        Assert.Equal("Share", cut.Find(".eov-head .eov-share").TextContent.Trim());
        cut.Find(".eov-share").Click();
        Assert.Equal(1, pressed);

        cut.Render(p => p.Add(c => c.ShareDone, true));
        Assert.Equal("Copied", cut.Find(".eov-share").TextContent.Trim());
    }

    // #7673 (boards EventConfidential, EventConfidentialFew; D52-X10 Q4) — the space's view of a confidential class: one number or «менше 3», the sentence that says why, and no money, queue, rows or attendance.
    private static ClassRosterView Concealed(int registered, bool fewer)
        => new(ClassRosterRole.Space, 12, registered, 0, 0, 0, 0, null, [], [], Concealed: true, FewerThanMinimum: fewer);

    [Fact]
    public void AConcealedRosterBelowThree_SaysFewerThanThreeAndWhy_AndShowsNothingBesides()
    {
        var cut = Draw(Concealed(0, fewer: true));

        Assert.Equal("fewer than 3", cut.Find("[data-testid=eov-booked-num]").TextContent.Trim());
        Assert.Contains("Fewer than three are booked", cut.Find("[data-testid=eov-concealed]").TextContent);
        Assert.Single(cut.FindAll(".eov-cell"));
        Assert.Empty(cut.FindAll(".eov-row[data-testid=eov-came-row]"));
    }

    [Fact]
    public void AConcealedRosterFromThree_ShowsTheCount_AndStillNoRowsOrMoney()
    {
        var cut = Draw(Concealed(7, fewer: false));

        Assert.Equal("7 / 12", cut.Find("[data-testid=eov-booked-num]").TextContent.Trim());
        Assert.Contains("Participants: 7", cut.Find("[data-testid=eov-concealed]").TextContent);
        Assert.Single(cut.FindAll(".eov-cell"));
    }

    // #7680 — the owner of a hall sees a renter's class as one number: no confidential note (it is not a confidential class), no rows, no money, no «+ Додати».
    [Fact]
    public void ARentedClassForTheHallOwner_ShowsTheCountAlone()
    {
        var cut = Draw(new ClassRosterView(ClassRosterRole.Space, 12, 4, 0, 0, 0, 0, null, [], [], HallCountOnly: true));

        Assert.Equal("4", cut.Find("[data-testid=eov-booked-num]").TextContent.Trim());
        Assert.Single(cut.FindAll(".eov-cell"));
        Assert.Empty(cut.FindAll("[data-testid=eov-concealed]"));
    }

    // #7680 layer 2 (board EventRentOwner) — «1 год · оренда», «400 ₴ оплачено», the count, the renter with «Написати», the sentence about the students, the alarm line.
    [Fact]
    public void ARentedClassForTheHallOwner_ShowsTheRentTheRenterAndTheAlarmLine()
    {
        var renter = Guid.NewGuid();
        Guid? written = null;
        var cut = Draw(
            new ClassRosterView(
                ClassRosterRole.Space, 12, 9, 0, 0, 0, 0, null, [], [], HallCountOnly: true,
                Rental: new RentedClassFacts("Марія Бондар", renter, 40000, RentPaid: true, ShelterMinutes: 3, HasShelter: true, DurationMinutes: 60)),
            onWrite: EventCallback.Factory.Create<Guid>(this, id => written = id));

        Assert.Equal("1 h", cut.Find("[data-testid=eov-rent-hours]").TextContent.Trim());
        Assert.Contains("400", cut.Find("[data-testid=eov-rent-sum]").TextContent);
        Assert.Equal("paid", cut.Find("[data-testid=eov-rent-state]").TextContent.Trim());
        Assert.Equal("9", cut.Find("[data-testid=eov-booked-num]").TextContent.Trim());
        Assert.Contains("Марія Бондар", cut.Find("[data-testid=eov-renter]").TextContent);
        Assert.NotEmpty(cut.Find("[data-testid=eov-rent-note]").TextContent);
        Assert.Contains("3 min", cut.Find("[data-testid=eov-rent-alarm]").TextContent);
        Assert.Empty(cut.FindAll("[data-testid=eov-roster-empty]"));

        cut.Find("[data-testid=eov-renter-write]").Click();
        Assert.Equal(renter, written);
    }

    [Fact]
    public void ARentedClassNotYetPaid_ReadsToPay_AndAFreeOneDrawsNoRentCell_AndNoShelterNoAlarmLine()
    {
        var due = Draw(new ClassRosterView(
            ClassRosterRole.Space, 12, 0, 0, 0, 0, 0, null, [], [], FewerThanMinimum: true, HallCountOnly: true,
            Rental: new RentedClassFacts("Марія Бондар", Guid.NewGuid(), 40000, RentPaid: false, ShelterMinutes: null, HasShelter: false, DurationMinutes: 90)));
        var free = Draw(new ClassRosterView(
            ClassRosterRole.Space, 12, 5, 0, 0, 0, 0, null, [], [], HallCountOnly: true,
            Rental: new RentedClassFacts(null, Guid.NewGuid(), null, RentPaid: false, ShelterMinutes: 0, HasShelter: true, DurationMinutes: 60)));

        Assert.Equal("to pay", due.Find("[data-testid=eov-rent-state]").TextContent.Trim());
        Assert.Equal("90 min", due.Find("[data-testid=eov-rent-hours]").TextContent.Trim());
        Assert.Empty(due.FindAll("[data-testid=eov-rent-alarm]"));
        Assert.Equal("fewer than 3", due.Find("[data-testid=eov-booked-num]").TextContent.Trim());
        Assert.Empty(free.FindAll("[data-testid=eov-rent-sum]"));
        Assert.Contains("inside the building", free.Find("[data-testid=eov-rent-alarm]").TextContent);
    }

    // Review of #12797 — the alarm line is the space's own rule: a space that continues on site or cancels must not read «Переходимо в укриття», and a shelter with no minutes declared draws no line.
    [Theory]
    [InlineData(ShelterAlarmOutcome.PauseAndShelter, 3, "3 min on foot")]
    [InlineData(ShelterAlarmOutcome.PauseAndShelter, 0, "inside the building")]
    [InlineData(ShelterAlarmOutcome.ContinueOnSite, 3, "continues on site")]
    [InlineData(ShelterAlarmOutcome.Cancel, 3, "is cancelled")]
    public void TheAlarmLine_FollowsTheSpacesRule(ShelterAlarmOutcome rule, int minutes, string expected)
    {
        var cut = Draw(new ClassRosterView(
            ClassRosterRole.Space, 12, 5, 0, 0, 0, 0, null, [], [], HallCountOnly: true,
            Rental: new RentedClassFacts("Марія Бондар", Guid.NewGuid(), null, RentPaid: false, ShelterMinutes: minutes, HasShelter: true, DurationMinutes: 60, AlarmRule: rule)));

        var line = cut.Find("[data-testid=eov-rent-alarm]").TextContent;
        Assert.Contains(expected, line);
        if (rule != ShelterAlarmOutcome.PauseAndShelter)
            Assert.DoesNotContain("shelter", line);
    }

    [Fact]
    public void AShelterWithNoMinutesDeclared_DrawsNoAlarmLine()
    {
        var cut = Draw(new ClassRosterView(
            ClassRosterRole.Space, 12, 5, 0, 0, 0, 0, null, [], [], HallCountOnly: true,
            Rental: new RentedClassFacts("Марія Бондар", Guid.NewGuid(), null, RentPaid: false, ShelterMinutes: null, HasShelter: true, DurationMinutes: 60)));

        Assert.Empty(cut.FindAll("[data-testid=eov-rent-alarm]"));
    }

    [Fact]
    public void AnOrdinaryRoster_HasNoConcealedNote()
    {
        var cut = Draw(Roster([Row("Ірина Шевчук", BookingPaymentMark.Paid, paid: 30000)]));

        Assert.Empty(cut.FindAll("[data-testid=eov-concealed]"));
    }

    // #10828 (boards SlotPaused, SlotAlarm, SlotMovedPending, EventOwnerStarted): a class that is running, paused, held by an alarm or moved says so in the eyebrow, after the space, and in one band under the time.
    [Fact]
    public void AStateEyebrowReplacesTheWhyAndWhenOne_AndTheBandStandsBetweenTheTimeAndTheStrip()
    {
        var cut = Render<EventOwnerView>(p => p
            .Add(c => c.Title, "Мобільність")
            .Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddHours(1))
            .Add(c => c.SpaceName, "Простір Дихання").Add(c => c.HallName, "Камерний зал")
            .Add(c => c.LeaderName, "Олена Коваль")
            .Add(c => c.Roster, Roster([Row("Ірина Шевчук", BookingPaymentMark.Paid, paid: 30000)]))
            .Add(c => c.EyebrowOverride, "now · paused")
            .Add(c => c.Banner, (RenderFragment)(b => b.AddMarkupContent(0, "<div class=\"ev-state-band\">Paused · resumes at 12:40</div>")))
            .Add(c => c.OnAdd, EventCallback.Empty));

        Assert.Equal("Простір Дихання · now · paused", cut.Find(".eov-eyebrow").TextContent.Trim());
        var html = cut.Markup;
        Assert.True(html.IndexOf("eov-when", StringComparison.Ordinal) < html.IndexOf("ev-state-band", StringComparison.Ordinal));
        Assert.True(html.IndexOf("ev-state-band", StringComparison.Ordinal) < html.IndexOf("eov-strip", StringComparison.Ordinal));
    }

    [Fact]
    public void WithoutAStateTheEyebrowAndBandAreTheUsualOnes()
    {
        var cut = Draw(Roster([Row("Ірина Шевчук", BookingPaymentMark.Paid, paid: 30000)]));

        Assert.DoesNotContain("now ·", cut.Find(".eov-eyebrow").TextContent);
        Assert.Empty(cut.FindAll(".ev-state-band"));
    }

    private static T InUk<T>(Func<T> body)
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            return body();
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    // #10770 (board EventOwnerPast, #9425) — the owner of a class that is over: «8 з 9 прийшли · 2 700 ₴ оплачено · 1 не прийшли», «Хто прийшов» with the people marked present, three and then «Ще N».
    private IRenderedComponent<EventOwnerView> DrawPast(ClassRosterView roster, int came, bool leaderOnly = false)
        => Render<EventOwnerView>(p => p
            .Add(c => c.Title, "Вечірня віньяса")
            .Add(c => c.StartUtc, Start.AddDays(-4)).Add(c => c.EndUtc, Start.AddDays(-4).AddHours(1))
            .Add(c => c.SpaceName, "Простір Дихання").Add(c => c.HallName, "Світлий зал")
            .Add(c => c.LeaderName, "Олена Коваль")
            .Add(c => c.LeaderOnly, leaderOnly)
            .Add(c => c.Roster, roster)
            .Add(c => c.Past, new FlowOS.Web.Profile.PastClassDto(came, [.. Enumerable.Range(1, came).Select(i => new FlowOS.Web.Profile.PastClassAttendeeDto(Guid.NewGuid(), $"Учень {i}", null))]))
            .Add(c => c.OnAdd, EventCallback.Empty));

    [Fact]
    public void AFinishedClass_SaysWhatCameOfIt_AndListsWhoCame_ThreeThenMore()
    {
        var rows = Enumerable.Range(1, 9).Select(i => Row($"Учень {i}", i <= 6 ? BookingPaymentMark.Paid : BookingPaymentMark.None, paid: i <= 6 ? 45000 : 0)).ToList();

        var cut = DrawPast(Roster(rows, sum: 270000), came: 8);

        var strip = cut.Find("[data-testid=eov-past-strip]").TextContent;
        Assert.True(strip.Contains("8 / 9"), strip);
        Assert.True(strip.Contains("2\u00A0700"), strip);
        Assert.Contains("1", cut.Find("[data-testid=eov-past-strip] .eov-cell:last-child .eov-num").TextContent);
        Assert.Equal(3, cut.FindAll("[data-testid=eov-came-row]").Count);
        Assert.Contains("5", cut.Find(".eov-more").TextContent);   // 8 came, three shown, «Ще 5»
        cut.Find(".eov-more").Click();
        Assert.Equal(8, cut.FindAll("[data-testid=eov-came-row]").Count);
    }

    [Fact]
    public void AFinishedClass_DrawsNoBookedList_NoAddKey_AndNoReplaceKey()
    {
        var rows = Enumerable.Range(1, 4).Select(i => Row($"Учень {i}", BookingPaymentMark.None)).ToList();

        var cut = DrawPast(Roster(rows), came: 3);

        Assert.Empty(cut.FindAll(".eov-add"));
        Assert.Empty(cut.FindAll(".eov-replace"));
        Assert.DoesNotContain(cut.FindAll(".eov-name"), n => n.TextContent.Contains("Учень 4"));   // the one who was booked and did not come has no row: the read carries no per-person «not came»
    }

    // #12719 (boards EventOwnerSoloPastAttended / DeskEventOwnerSoloPastAttended) — the teacher's own class with no studio, once the attendance of it exists: the strip of what came of it, and one line saying they ran it.
    private IRenderedComponent<EventOwnerView> DrawOwnPast(FlowOS.Web.Profile.PastClassDto? past, ClassRosterView roster)
        => Render<EventOwnerView>(p => p
            .Add(c => c.Title, "Йога в парку")
            .Add(c => c.StartUtc, Start.AddDays(-4)).Add(c => c.EndUtc, Start.AddDays(-4).AddHours(1))
            .Add(c => c.OwnClass, true).Add(c => c.YouLead, true).Add(c => c.Phase, OwnClassPhase.Finished)
            .Add(c => c.Roster, roster)
            .Add(c => c.Past, past)
            .Add(c => c.OnAdd, EventCallback.Empty));

    [Fact]
    public void AnOwnFinishedClassWithAttendance_DrawsWhatCameOfIt_AndTheLineThatYouRanIt()
    {
        var rows = Enumerable.Range(1, 6).Select(i => Row($"Учень {i}", BookingPaymentMark.None)).ToList();

        var cut = DrawOwnPast(new FlowOS.Web.Profile.PastClassDto(5, [.. Enumerable.Range(1, 5).Select(i => new FlowOS.Web.Profile.PastClassAttendeeDto(Guid.NewGuid(), $"Учень {i}", null))]), Roster(rows));

        Assert.Contains("5 / 6", cut.Find("[data-testid=eov-past-strip]").TextContent);
        Assert.Contains("You ran this class", cut.Find("[data-testid=eov-conducted]").TextContent);
        Assert.Equal(3, cut.FindAll("[data-testid=eov-came-row]").Count);
        Assert.Empty(cut.FindAll("[data-testid=eov-own-past-strip]"));
    }

    [Fact]
    public void AnOwnFinishedClassWithNoAttendanceRead_KeepsTheStripOfTheFlagOffBoard_AndNoLine()
    {
        var rows = Enumerable.Range(1, 6).Select(i => Row($"Учень {i}", BookingPaymentMark.None)).ToList();

        var cut = DrawOwnPast(null, Roster(rows));

        Assert.NotEmpty(cut.FindAll("[data-testid=eov-own-past-strip]"));
        Assert.Empty(cut.FindAll("[data-testid=eov-conducted]"));
        Assert.Empty(cut.FindAll("[data-testid=eov-past-strip]"));
    }

    [Fact]
    public void AFinishedClassOfASpace_HasNoLineThatYouRanIt()
    {
        var cut = DrawPast(Roster(Enumerable.Range(1, 3).Select(i => Row($"Учень {i}", BookingPaymentMark.None)).ToList()), came: 3);

        Assert.Empty(cut.FindAll("[data-testid=eov-conducted]"));
    }

    [Fact]
    public void AFinishedClassOfALeaderWhoDoesNotHostIt_HasNoSum()
    {
        var cut = DrawPast(Roster(Enumerable.Range(1, 2).Select(i => Row($"Учень {i}", BookingPaymentMark.None)).ToList(), sum: null), came: 2, leaderOnly: true);

        Assert.Equal(2, cut.FindAll("[data-testid=eov-past-strip] .eov-cell").Count);
        Assert.DoesNotContain("₴", cut.Find("[data-testid=eov-past-strip]").TextContent);
    }

    // #10379 (board SlotPower, DEC-409) — one quiet line under the time: the planned outage, as information. No key, no status; absent when there is nothing to say.
    [Fact]
    public void TheHostsSheet_WithAnOutage_DrawsOneQuietLineUnderTheTime_InUkrainian()
    {
        var cut = InUk(() => Render<EventOwnerView>(p => p
            .Add(c => c.Title, "Вечірня віньяса")
            .Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddHours(1))
            .Add(c => c.SpaceName, "Простір Дихання")
            .Add(c => c.PowerOutage, new FlowOS.Web.Scheduling.EventPowerOutage("12:00–16:00", HasGenerator: true))
            .Add(c => c.Roster, Roster([Row("Ірина", BookingPaymentMark.Paid)]))
            .Add(c => c.OnAdd, EventCallback.Empty)));

        var line = cut.Find("[data-testid='eov-power']");
        Assert.Equal("За графіком світла не буде 12:00–16:00", line.QuerySelector(".eov-power-line")!.TextContent.Trim());
        Assert.Equal("status", line.GetAttribute("role"));
        Assert.Empty(line.QuerySelectorAll("button"));
        // #12325 (board SlotPower): the one link is the source of the data.
        var source = Assert.Single(line.QuerySelectorAll("a"));
        Assert.Equal("Дані: outage-data-ua", source.TextContent.Trim());
        Assert.Equal("https://github.com/uapowerguardkit/outage-data-ua", source.GetAttribute("href"));
        Assert.Equal("_blank", source.GetAttribute("target"));
        Assert.Equal("noopener noreferrer", source.GetAttribute("rel"));
    }

    [Fact]
    public void TheHostsSheet_WithNoOutage_DrawsNoLine()
    {
        Assert.Empty(Draw(Roster([Row("Ірина", BookingPaymentMark.Paid)])).FindAll("[data-testid='eov-power']"));
    }

    // #9212 — boards EventOwner / EventOwnerLeads: the class description sits under the date line, and a class without one draws no paragraph.
    [Theory]
    [InlineData("Повільна практика на розтяжку й дихання.", true)]
    [InlineData(null, false)]
    public void TheClassDescription_IsShownUnderTheDate_OnlyWhenThereIsOne(string? description, bool shown)
    {
        var cut = Render<EventOwnerView>(p => p
            .Add(c => c.Title, "Вечірня віньяса")
            .Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddHours(1))
            .Add(c => c.SpaceName, "Простір Дихання").Add(c => c.LeaderName, "Олена Коваль")
            .Add(c => c.Description, description)
            .Add(c => c.Roster, Roster([Row("Ірина Шевчук", BookingPaymentMark.Paid)]))
            .Add(c => c.OnAdd, EventCallback.Empty));

        Assert.Equal(shown, cut.FindAll(".eov-desc").Count == 1);
        if (shown)
            Assert.Equal(description, cut.Find(".eov-desc").TextContent);
    }

    [Fact]
    public void TheStrip_SaysBookedPaidQueuedAndTheSum()
    {
        var cut = Draw(Roster([Row("Ірина Шевчук", BookingPaymentMark.Paid, paid: 30000), Row("Анна Мороз", BookingPaymentMark.Membership)], queued: 2));

        var cells = cut.FindAll(".eov-cell").Select(c => c.TextContent.Replace(" ", " ")).ToList();
        Assert.Equal(4, cells.Count);
        Assert.Contains("2 / 12", cells[0]);
        Assert.Contains("1", cells[1]);
        Assert.Contains("2", cells[2]);
        Assert.Contains("2 700 ₴", cells[3]);
    }

    [Fact]
    public void ARow_ShowsTheNote_TheFirstTimeBadge_AndWhatThePersonPaid()
    {
        var cut = Draw(Roster([Row("Ірина Шевчук", BookingPaymentMark.Paid, first: true, note: "після травми коліна", paid: 30000)]));

        var row = cut.FindAll(".eov-row").Last().TextContent.Replace(" ", " ");
        Assert.Contains("Ірина Шевчук", row);
        Assert.Contains("note: після травми коліна", row);
        Assert.Contains("first time", row);
        Assert.Contains("paid", row);
        Assert.Contains("300 ₴", row);
    }

    [Fact]
    public void AMembershipSeat_IsNotMoney_AndAnUnpaidOneIsMarked()
    {
        var cut = Draw(Roster([Row("Анна Мороз", BookingPaymentMark.Membership), Row("Тетяна Гнатюк", BookingPaymentMark.AwaitingPayment)]));

        var rows = cut.FindAll(".eov-row").TakeLast(2).Select(r => r.TextContent).ToList();
        Assert.Contains("membership", rows[0]);
        Assert.DoesNotContain("₴", rows[0]);
        Assert.Contains("unpaid", rows[1]);
        Assert.Single(cut.FindAll(".eov-badge--owed"));
    }

    [Fact]
    public void MoreThanThree_ShowsThree_AndTheLinkSaysHowManyMoreAndTheQueue_ThenTheRestOpens()
    {
        var rows = Enumerable.Range(1, 9).Select(i => Row($"Учень {i}", BookingPaymentMark.Paid, paid: 30000)).ToList();
        var cut = Draw(Roster(rows, queued: 2));

        Assert.Equal(3, cut.FindAll(".eov-row").Count - 1);   // minus the leader's row
        var more = cut.Find(".eov-more");
        Assert.Equal("6 more booked · Queue 2", more.TextContent);

        more.Click();

        Assert.Equal(9 + 2, cut.FindAll(".eov-row").Count - 1);   // all nine and the two in the queue
        Assert.Equal("true", cut.Find(".eov-more").GetAttribute("aria-expanded"));
    }

    [Fact]
    public void WithThreeOrFewerAndNoQueue_ThereIsNoLink()
    {
        var cut = Draw(Roster([Row("Анна Мороз", BookingPaymentMark.Membership)]));

        Assert.Empty(cut.FindAll(".eov-more"));
    }

    [Fact]
    public void TheAddEntry_TakesThePlaceOfTheHint_OnlyWhereTheHostMayAdd()
    {
        var withAdd = Draw(Roster([Row("Анна Мороз", BookingPaymentMark.Membership)]), canAdd: true);
        var without = Draw(Roster([Row("Анна Мороз", BookingPaymentMark.Membership)]), canAdd: false);

        Assert.Single(withAdd.FindAll(".eov-add"));
        Assert.Empty(withAdd.FindAll(".eov-hint"));
        Assert.Empty(without.FindAll(".eov-add"));
        Assert.Single(without.FindAll(".eov-hint"));
    }

    // #11447 (board EventOwnerEmpty) — a class nobody is registered on still has the «Записані» header with «+ Додати»: the header used to render
    // only with a row in it, so on prod (0 / 8 almost everywhere) the owner could not add the FIRST student.
    [Fact]
    public void AClassWithNobodyRegistered_KeepsTheAddKeyInTheHeader_AndOneQuietLine()
    {
        var cut = Draw(Roster([]), canAdd: true);

        Assert.Single(cut.FindAll(".eov-add"));
        Assert.Single(cut.FindAll("[data-testid=eov-roster-empty]"));
        Assert.Contains(cut.FindAll(".eov-label"), l => l.TextContent.Contains("Booked", StringComparison.Ordinal));
    }

    // The control: where the host may NOT add, an empty roster draws nothing — no header, no key, no line (as before).
    [Fact]
    public void AClassWithNobodyRegistered_AndNoRightToAdd_DrawsNoRosterAtAll()
    {
        var cut = Draw(Roster([]), canAdd: false);

        Assert.Empty(cut.FindAll(".eov-add"));
        Assert.Empty(cut.FindAll("[data-testid=eov-roster-empty]"));
    }

    [Fact]
    public void TheLeaderRow_SaysYouAreTheOwner_AndOffersNoSubstitution()
    {
        var cut = Draw(Roster([Row("Анна Мороз", BookingPaymentMark.Membership)]));

        var leader = cut.FindAll(".eov-row").First();
        Assert.Contains("Олена Коваль", leader.TextContent);
        Assert.Contains("you · space owner", leader.TextContent);
        Assert.Empty(leader.QuerySelectorAll("button, a"));   // «Замінити ведучу» opens a flow that is not built — a task under #8294
    }

    // #10828 layer 3f (boards EventTeacher, DeskEventTeacher): the leader who does not host the class is shown no row of herself; the host's view keeps its «Веде» row.
    [Fact]
    public void ALeaderWhoDoesNotHostTheClass_HasNoLeaderRow_WhileTheHostKeepsHers()
    {
        var roster = Roster([Row("Анна Мороз", BookingPaymentMark.Membership)]);

        var leader = Render<EventOwnerView>(p => p
            .Add(c => c.Title, "Вечірня віньяса").Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddHours(1))
            .Add(c => c.SpaceName, "Простір Дихання").Add(c => c.LeaderName, "Олена Коваль")
            .Add(c => c.LeaderOnly, true).Add(c => c.Roster, roster).Add(c => c.OnAdd, EventCallback.Empty));
        var host = Draw(roster);

        Assert.Empty(leader.FindAll(".eov-face--leader"));
        Assert.DoesNotContain("Олена Коваль", string.Join(" ", leader.FindAll(".eov-name").Select(e => e.TextContent)));
        Assert.Single(host.FindAll(".eov-face--leader"));
    }

    // What the page hands in as AfterCounts is drawn right under the numbers and above the list.
    [Fact]
    public void AfterCounts_IsDrawnRightUnderTheNumbers_AboveTheList()
    {
        var cut = Render<EventOwnerView>(p => p
            .Add(c => c.Title, "Вечірня віньяса").Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddHours(1))
            .Add(c => c.SpaceName, "Простір Дихання").Add(c => c.LeaderName, "Олена Коваль")
            .Add(c => c.LeaderOnly, true).Add(c => c.YouLead, true)
            .Add(c => c.Roster, Roster([Row("Анна Мороз", BookingPaymentMark.Membership)]))
            .Add(c => c.OnAdd, EventCallback.Empty)
            .Add(c => c.AfterCounts, (RenderFragment)(b => b.AddMarkupContent(0, "<div data-testid=\"after-counts\">x</div>"))));

        var row = cut.Find("[data-testid=after-counts]");
        Assert.Contains("eov-strip", row.PreviousElementSibling!.ClassList);
        Assert.Contains("eov-label", row.NextElementSibling!.ClassList);
    }

    // #10828 layer 3g (D52-X43, boards EventOwnerSolo / EventOwnerSoloEmpty): the teacher's own class that has no studio — «Ваше заняття» in the eyebrow, no row of herself, the notes are hers alone,
    // and the sum cell only when the roster carries a sum (a class with no price has none).
    private IRenderedComponent<EventOwnerView> DrawOwn(ClassRosterView roster)
        => Render<EventOwnerView>(p => p
            .Add(c => c.Title, "Йога в парку").Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddHours(1))
            .Add(c => c.LeaderName, "Олена Коваль").Add(c => c.OwnClass, true).Add(c => c.YouLead, true)
            .Add(c => c.HallName, "Парк Шевченка").Add(c => c.Roster, roster).Add(c => c.OnAdd, EventCallback.Empty));

    [Fact]
    public void TheOwnClass_HasYourClassEyebrow_NoLeaderRow_AndTheNotesAreYoursAlone()
    {
        var cut = DrawOwn(Roster([Row("Анна Мороз", BookingPaymentMark.None)], sum: 0));

        Assert.StartsWith("Your class", cut.Find(".eov-eyebrow").TextContent.Trim());
        Assert.Empty(cut.FindAll(".eov-face--leader"));
        Assert.Contains("Парк Шевченка", cut.Find(".eov-when").TextContent);
        Assert.Equal("notes are yours alone", cut.Find(".eov-hint").TextContent.Trim());
    }

    // Board EventOwnerSoloEmpty (D52-X38): a class nobody booked keeps the heading «Записані» and one quiet line where the rows would be.
    [Fact]
    public void TheOwnClass_WithNobodyBooked_KeepsTheHeadingAndTheQuietLine()
    {
        var cut = DrawOwn(Roster([], sum: 0));

        Assert.NotEmpty(cut.FindAll("[data-testid=eov-roster-empty]"));
        Assert.Contains("notes are yours alone", cut.Find(".eov").TextContent);
    }

    [Fact]
    public void TheOwnClass_HasTheSumCellOnlyWhenTheRosterCarriesASum()
    {
        var priced = DrawOwn(Roster([Row("Анна Мороз", BookingPaymentMark.None)], sum: 0));
        var free = DrawOwn(Roster([Row("Анна Мороз", BookingPaymentMark.None)], sum: null));

        Assert.Equal(4, priced.FindAll(".eov-strip .eov-cell").Count);
        Assert.Equal(3, free.FindAll(".eov-strip .eov-cell").Count);
        Assert.Contains("0 ₴", priced.Find(".eov-strip").TextContent);
    }

    // The leader in someone else's space reads the owner's text of her hint (D52-X43): her act on the booked is «Розсилка» only; the space changes bookings.
    [Fact]
    public void ALeaderWhoDoesNotHostTheClass_ReadsThatTheSpaceChangesBookings()
    {
        var cut = Render<EventOwnerView>(p => p
            .Add(c => c.Title, "Вечірня віньяса").Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddHours(1))
            .Add(c => c.SpaceName, "Простір Дихання").Add(c => c.LeaderName, "Олена Коваль")
            .Add(c => c.LeaderOnly, true).Add(c => c.Roster, Roster([Row("Анна Мороз", BookingPaymentMark.Membership)])).Add(c => c.OnAdd, EventCallback.Empty));

        Assert.Equal("you see the notes · the space changes bookings", cut.Find(".eov-hint").TextContent.Trim());
    }

    [Fact]
    public void EveryVisibleLabel_IsUkrainian_WithNoLatinWord()
    {
        var texts = InUk(() =>
        {
            var cut = Draw(Roster(
                [Row("Ірина Шевчук", BookingPaymentMark.Paid, first: true, note: "коліно", paid: 30000), Row("Анна Мороз", BookingPaymentMark.Membership),
                 Row("Тетяна Гнатюк", BookingPaymentMark.AwaitingPayment), Row("Четверта", BookingPaymentMark.Paid, paid: 100)], queued: 2), canAdd: false);
            return cut.FindAll(".eov-eyebrow, .eov-cap, .eov-sub, .eov-badge, .eov-pay, .eov-hint, .eov-label span, .eov-more, .eov-note")
                .Select(e => e.TextContent.Replace(" ", " ").Trim()).ToList();
        });

        Assert.Contains(texts, t => t.StartsWith("Простір Дихання · ви ведете"));
        Assert.Contains("записано", texts);
        Assert.Contains("оплатили", texts);
        Assert.Contains("у черзі", texts);
        Assert.Contains("сума", texts);
        Assert.Contains("ви · власник простору", texts);
        Assert.Contains("вперше", texts);
        Assert.Contains("не оплачено", texts);
        Assert.Contains("Ще 1 записаний · Черга 2", texts);
        // The names and the notes are the people's own words; everything else is ours, and has no Latin letter in it.
        Assert.All(texts.Where(t => !t.Contains("Простір Дихання") && !t.Contains("нотатка")),
            t => Assert.DoesNotMatch("[A-Za-z]", t.Replace("₴", string.Empty)));
    }

    // #11736 (boards EventOwnerRentedPartPaid): a seat of her own class in a rented hall that has paid part of its price is «частково», says what is still owed above the tap that takes the rest, and is not counted as paid in full.
    [Fact]
    public void ARentedSeatThatPaidPart_ReadsPartly_WithWhatIsLeftAboveTheTap_AndIsNotPaidInFull()
    {
        var partly = new ClassRosterRow(Guid.NewGuid(), Guid.NewGuid(), "Тетяна Гнатюк", false, "Confirmed", null, BookingPaymentMark.AwaitingPayment, null, 10000, null, 20000);
        var roster = Roster([Row("Ірина Шевчук", BookingPaymentMark.Paid, paid: 30000), partly], sum: 40000);
        ClassRosterRow? tapped = null;

        var (badge, tap, paidCell) = InUk(() =>
        {
            var cut = Render<EventOwnerView>(p => p
                .Add(c => c.Title, "Ранкова йога").Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddHours(1))
                .Add(c => c.LeaderName, "Олена Коваль").Add(c => c.OwnClass, true).Add(c => c.YouLead, true).Add(c => c.SeatsPaidByOrder, true)
                .Add(c => c.HallName, "Камерний зал").Add(c => c.Roster, roster).Add(c => c.OnAdd, EventCallback.Empty)
                .Add(c => c.OnMarkPaid, EventCallback.Factory.Create<ClassRosterRow>(this, r => tapped = r)));
            var button = cut.Find("button.eov-pay--tap");
            var texts = (cut.Find(".eov-badge--owed").TextContent, button.TextContent.Replace(" ", " ").Trim() + (button.QuerySelector("br") is null ? " (one line)" : string.Empty), cut.FindAll(".eov-cap").Select(e => e.TextContent).ToList());
            button.Click();
            return texts;
        });

        Assert.Equal("частково", badge);
        Assert.Equal("ще 200 ₴на місці", tap);
        Assert.Same(partly, tapped);
        Assert.Contains("оплатили", paidCell);
    }

    // #7635, #13014 (boards EventDesk*) — the space reads where each person booked, on the line under the name beside the payment; the header names it at 1440.
    // A leader who is not the space, and a class of her own, read the payment there and no source.
    [Fact]
    public void TheSpace_ReadsWhereEachPersonBooked_TheLeaderAndAnOwnClassDoNot()
    {
        var rows = new[]
        {
            Row("Олег П.", BookingPaymentMark.Paid, paid: 30000) with { Source = RosterEntryPoint.Qr },
            Row("Леся Коваленко", BookingPaymentMark.Membership) with { Source = RosterEntryPoint.App },
            Row("Ірина Шевчук", BookingPaymentMark.Paid, paid: 30000),
        };

        var (under, head, leaderUnder, ownUnder) = InUk(() =>
        {
            var cut = Draw(SpaceRoster(rows));
            var leader = Draw(Roster(rows) with { Role = ClassRosterRole.Leader });
            var own = Render<EventOwnerView>(p => p
                .Add(c => c.Title, "Ранкова йога").Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddHours(1))
                .Add(c => c.LeaderName, "Олена Коваль").Add(c => c.OwnClass, true).Add(c => c.YouLead, true)
                .Add(c => c.Roster, Roster(rows)).Add(c => c.OnAdd, EventCallback.Empty));
            return (Under(cut), cut.Find(".eov-cols").TextContent, Under(leader), Under(own));
        });

        static List<string> Under(IRenderedComponent<EventOwnerView> cut) =>
            cut.FindAll(".eov-under").Select(e => e.TextContent.Replace('\u00a0', ' ').Replace('\u202f', ' ')).ToList();

        Assert.Equal(["оплачено 300 ₴ · QR", "абонемент · застосунок", "оплачено 300 ₴"], under);
        Assert.Equal(["оплачено 300 ₴", "абонемент", "оплачено 300 ₴"], leaderUnder);
        Assert.Equal(leaderUnder, ownUnder);
        Assert.Equal("ім’я · оплата · звідки", head);
        var forLeader = Draw(Roster(rows) with { Role = ClassRosterRole.Leader });
        Assert.Empty(forLeader.FindAll(".eov-cols"));
    }

    // ── EventOwnerBooked: the owner of the space is booked on a class someone else leads ──────────────────────────────────────────────

    private static ClassRosterView SpaceRoster(IReadOnlyList<ClassRosterRow> rows, int queued = 0)
        => Roster(rows, queued) with { Role = ClassRosterRole.Space };

    [Fact]
    public void Booked_TheBandSaysYouAreBooked_AndOffersToCancelOnlyYourOwn()
    {
        var own = Row("Олена Коваль", BookingPaymentMark.Paid, paid: 30000);
        var cancelled = 0;
        var cut = DrawBooked(SpaceRoster([own, Row("Ірина Шевчук", BookingPaymentMark.Paid, paid: 30000)]), own.BookingId, onCancel: EventCallback.Factory.Create(this, () => cancelled++));

        Assert.Contains("You are booked", cut.Find(".eov-own").TextContent);
        cut.Find(".eov-own-cancel").Click();
        Assert.Equal(1, cancelled);
        Assert.Equal(1, cut.FindAll(".eov-row").Count(r => r.TextContent.Contains("(you)")));
        Assert.DoesNotContain("(you)", cut.FindAll(".eov-row").Last().TextContent);
    }

    [Fact]
    public void Booked_ABookingFromAMembership_SaysSo_AndWithoutOneDoesNot()
    {
        var own = Row("Олена Коваль", BookingPaymentMark.Membership);
        var other = Row("Олена Коваль", BookingPaymentMark.Paid, paid: 30000);

        Assert.Contains("membership", DrawBooked(SpaceRoster([own]), own.BookingId).Find(".eov-own").TextContent);
        Assert.DoesNotContain("membership", DrawBooked(SpaceRoster([other]), other.BookingId).Find(".eov-own").TextContent);
    }

    [Fact]
    public void Booked_TheStripIsThree_BookedReceivedQueued_AndNothingOfALeadersPaidCount()
    {
        var own = Row("Олена Коваль", BookingPaymentMark.Paid, paid: 270000);
        var cut = DrawBooked(SpaceRoster([own], queued: 2), own.BookingId);

        var cells = cut.FindAll(".eov-cell").Select(c => c.TextContent.Replace("\u00A0", " ")).ToList();
        Assert.Equal(3, cells.Count);
        Assert.Contains("1 / 12", cells[0]);
        Assert.Contains("2 700 ₴", cells[1]);
        Assert.Contains("received", cells[1]);
        Assert.Contains("2", cells[2]);
        Assert.NotEmpty(cut.FindAll(".eov-strip--three"));
    }

    [Fact]
    public void Booked_TheLeaderIsSomeoneElse_AndTheNotesAreTheirsAlone()
    {
        var own = Row("Олена Коваль", BookingPaymentMark.Paid, paid: 30000);
        var cut = DrawBooked(SpaceRoster([own]), own.BookingId);

        var leader = cut.FindAll(".eov-row").First();
        Assert.Contains("Марія Бондар", leader.TextContent);
        Assert.Contains("leader", leader.TextContent);
        Assert.DoesNotContain("space owner", leader.TextContent);
        Assert.Contains("notes — the leader only", cut.Find(".eov-hint").TextContent);
        Assert.DoesNotContain("you lead", cut.Find(".eov-eyebrow").TextContent);
        Assert.Empty(cut.FindAll(".eov-note"));
    }

    [Fact]
    public void Booked_TheMoreLink_SaysOnlyHowManyMoreAreBooked_TheQueueIsACellOfItsOwn()
    {
        var rows = Enumerable.Range(1, 9).Select(i => Row($"Учень {i}", BookingPaymentMark.Paid, paid: 30000)).ToList();
        var cut = DrawBooked(SpaceRoster(rows, queued: 2), rows[0].BookingId);

        Assert.Equal("6 more booked", cut.Find(".eov-more").TextContent);
    }

    [Fact]
    public void Booked_WithNoCancelWindow_TheBandOffersNoWayOut()
    {
        var own = Row("Олена Коваль", BookingPaymentMark.Paid, paid: 30000);
        var cut = DrawBooked(SpaceRoster([own]), own.BookingId, canCancel: false);

        Assert.NotEmpty(cut.FindAll(".eov-own"));          // the positive half: the band IS drawn
        Assert.Empty(cut.FindAll(".eov-own-cancel"));
    }

    // DEC-255 D21-S1 (#7432, #10377, board EventOwner): «Замінити» stands at the end of the leader row, and only when the detail says the leader may be replaced.
    [Fact]
    public void TheLeaderRow_DrawsTheReplaceEntryOnlyWhenOffered_AndPressingItRaisesTheCallback()
    {
        var pressed = 0;
        var roster = Roster([Row("Ірина", BookingPaymentMark.Paid)]);
        var without = Render<EventOwnerView>(p => p.Add(c => c.Title, "Вечірня віньяса").Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddHours(1))
            .Add(c => c.LeaderName, "Марія Бондар").Add(c => c.Roster, roster).Add(c => c.OnAdd, EventCallback.Empty));
        Assert.Empty(without.FindAll(".eov-replace"));
        Assert.NotEmpty(without.FindAll(".eov-row-tx"));   // the leader row IS there: the entry is withheld, not the row

        var offered = InUk(() => Render<EventOwnerView>(p => p.Add(c => c.Title, "Вечірня віньяса").Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddHours(1))
            .Add(c => c.LeaderName, "Марія Бондар").Add(c => c.Roster, roster).Add(c => c.OnAdd, EventCallback.Empty)
            .Add(c => c.CanReplaceLeader, true).Add(c => c.OnReplaceLeader, EventCallback.Factory.Create(this, () => pressed++))));

        var link = offered.Find(".eov-replace");
        Assert.Equal("Замінити", link.TextContent.Trim());
        link.Click();
        Assert.Equal(1, pressed);
    }

    [Fact]
    public void Booked_EveryVisibleLabelIsUkrainian_WithNoLatinWord()
    {
        var texts = InUk(() =>
        {
            var own = Row("Олена Коваль", BookingPaymentMark.Membership);
            var cut = DrawBooked(SpaceRoster([own, Row("Ірина Шевчук", BookingPaymentMark.Paid, first: true, paid: 30000)], queued: 1), own.BookingId);
            return cut.FindAll(".eov-eyebrow, .eov-cap, .eov-sub, .eov-badge, .eov-pay, .eov-hint, .eov-own span, .eov-own-cancel, .eov-label span")
                .Select(e => e.TextContent.Replace("\u00A0", " ").Trim()).ToList();
        });

        Assert.Contains("Ви записані · абонемент", texts);
        Assert.Contains("Скасувати свій запис", texts);
        Assert.Contains("ведучий", texts);
        Assert.Contains("нотатки — лише ведучому", texts);
        Assert.Contains("оплачено", texts);
        Assert.All(texts.Where(t => !t.StartsWith("Простір Дихання")), t => Assert.DoesNotMatch("[A-Za-z]", t.Replace("₴", string.Empty)));
    }
}
