// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// components/FlowFeedItem/spec.md → The class row (D13-R1…R7, DEC-370): the one state by priority, the two-mark ceiling, the alert precedence and the muting rule,
// stated as facts apart from any markup.
public sealed class ClassRowPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 20, 12, 0, 0, TimeSpan.Zero);

    private static FeedEventItemDto Item(
        TimeSpan? startsIn = null, int minutes = 60, int capacity = 12, int? booked = 3, Guid? bookingId = null,
        ViewerAttendanceMark past = ViewerAttendanceMark.Unknown, int? attended = null, BookingPaymentMark payment = BookingPaymentMark.None,
        DateTimeOffset? original = null, DateTimeOffset? resume = null, bool individual = false, int? queue = null, int? place = null)
    {
        var start = Now + (startsIn ?? TimeSpan.FromHours(2));
        return new FeedEventItemDto(
            Guid.NewGuid(), "Вечірня віньяса", start, start.AddMinutes(minutes), "Студія", "Марія Бондар", CapacityTotal: capacity, CapacityBooked: booked,
            BookingId: bookingId, PastMark: past, AttendedCount: attended, PaymentMark: payment, IsIndividual: individual,
            OriginalStart: original, ResumeAt: resume, QueueCount: queue, QueuePlace: place);
    }

    private sealed record CancelledItem(IEventFeedItem Inner) : IEventFeedItem
    {
        Guid IFeedItem.Id => Inner.Id;
        string IFeedItem.Title => Inner.Title;
        DateTimeOffset IFeedItem.FeedTime => Inner.FeedTime;
        string? IFeedItem.AccentElement => null;
        FeedItemKind IFeedItem.Kind => FeedItemKind.Schedule;
        DateTimeOffset IEventFeedItem.StartUtc => Inner.StartUtc;
        DateTimeOffset IEventFeedItem.EndUtc => Inner.EndUtc;
        string? IEventFeedItem.InstructorName => Inner.InstructorName;
        string? IEventFeedItem.InstructorPhotoUrl => null;
        string IEventFeedItem.StudioName => Inner.StudioName;
        string? IEventFeedItem.Location => null;
        int IEventFeedItem.CapacityTotal => Inner.CapacityTotal;
        int? IEventFeedItem.CapacityBooked => Inner.CapacityBooked;
        Guid? IEventFeedItem.BookingId => Inner.BookingId;
        bool IEventFeedItem.IsCancelled => true;
    }

    private static ClassRowFacts Facts(IEventFeedItem item, bool alert = false, ClassRowAlertKind kind = ClassRowAlertKind.MarkAttendance) => ClassRowPolicy.For(item, Now, alert, kind);

    [Theory]
    [InlineData("Марія Бондар", "Марія Б.")]
    [InlineData("марія бондар", "марія Б.")]
    [InlineData("Марія", "Марія")]
    [InlineData("Марія Іванівна Бондар", "Марія Б.")]
    [InlineData("  ", "")]
    [InlineData("Anna (Ann) Lee", "Anna L.")]
    [InlineData("Марія\u00A0Бондар", "Марія Б.")]
    [InlineData("Марія 🙂", "Марія")]
    [InlineData(null, "")]
    public void TeacherShort_IsFirstNameAndTheLastInitial(string? full, string expected) =>
        Assert.Equal(expected, ClassRowPolicy.TeacherShort(full));

    // #8147, board Statuses: the waiting person's own row says «у черзі · N» in the «yours» slot — after «записано», before capacity — and a booking outranks a place in the line.
    [Fact]
    public void AClassThePersonWaitsFor_SaysTheirPlace_AheadOfCapacity_AndABookingOutranksIt()
    {
        var queued = Facts(Item(booked: 12, place: 2));
        Assert.Equal(ClassRowStateKind.Queued, queued.State);
        Assert.Equal(2, queued.StateFirst);

        Assert.Equal(ClassRowStateKind.Booked, Facts(Item(bookingId: Guid.NewGuid(), place: 2)).State);
        Assert.Equal(ClassRowStateKind.Paused, Facts(Item(resume: Now + TimeSpan.FromHours(3), place: 2)).State);
        Assert.Equal(ClassRowStateKind.Full, Facts(Item(booked: 12)).State);   // the control: with no place the same class is simply full
    }

    [Fact]
    public void TheHostsUnpaidLine_CarriesTheDashedMoneyMark_AndTheLineIsTheKindItWas()
    {
        var facts = Facts(Item(), alert: true, kind: ClassRowAlertKind.Unpaid);

        Assert.Equal(ClassRowAlertKind.Unpaid, facts.Alert);
        Assert.Equal([ClassRowMark.PendingMoney], facts.Marks);
    }

    [Fact]
    public void TheUnpaidMark_SitsBehindAQueue_AndNeverTwice()
    {
        Assert.Equal(
            [ClassRowMark.Queue, ClassRowMark.PendingMoney],
            Facts(Item(capacity: 12, booked: 12, queue: 2), alert: true, kind: ClassRowAlertKind.Unpaid).Marks);
        Assert.Equal(
            [ClassRowMark.PendingMoney],
            Facts(Item(payment: BookingPaymentMark.AwaitingPayment), alert: true, kind: ClassRowAlertKind.Unpaid).Marks);
    }

    [Fact]
    public void ARefundOwedLine_IsNotAMoneyMark_AndAPausedOrMovedClassKeepsItsOwnLine()
    {
        Assert.Empty(Facts(Item(startsIn: TimeSpan.FromHours(-5)), alert: true, kind: ClassRowAlertKind.RefundOwed).Marks);
        Assert.Equal(
            ClassRowAlertKind.Moved,
            Facts(Item(original: Now.AddHours(1), startsIn: TimeSpan.FromHours(3)), alert: true, kind: ClassRowAlertKind.Unpaid).Alert);
    }

    [Fact]
    public void AQueue_IsTheFirstMark_AheadOfMoney_AndOnlyTwoAreDrawn()
    {
        var facts = Facts(Item(capacity: 12, booked: 12, queue: 2, payment: BookingPaymentMark.AwaitingPayment));

        Assert.Equal([ClassRowMark.Queue, ClassRowMark.PendingMoney], facts.Marks);
        Assert.Equal(ClassRowStateKind.Full, facts.State);
    }

    [Fact]
    public void ALeftoverQueue_OnAClassThatEnded_DrawsNoMark_AndDoesNotCostMoneyItsPlace()
    {
        var facts = Facts(Item(startsIn: TimeSpan.FromHours(-5), capacity: 12, booked: 12, queue: 3, payment: BookingPaymentMark.Paid));

        Assert.Equal([ClassRowMark.PaidMoney], facts.Marks);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    public void NoQueue_DrawsNoQueueMark(int? queue) => Assert.DoesNotContain(ClassRowMark.Queue, Facts(Item(queue: queue)).Marks);

    [Fact]
    public void ACancelledClass_SaysCancelled_AndIsStruckAndMuted()
    {
        var facts = Facts(new CancelledItem(Item(startsIn: TimeSpan.FromHours(-5), bookingId: Guid.NewGuid())));

        Assert.Equal(ClassRowStateKind.Cancelled, facts.State);
        Assert.True(facts.TimeStruck);
        Assert.True(facts.TitleStruck);
        Assert.True(facts.Muted);
    }

    [Fact]
    public void ACancelledClass_WithAnAlert_IsNotMuted()
    {
        var facts = Facts(new CancelledItem(Item()), alert: true);

        Assert.Equal(ClassRowAlertKind.MarkAttendance, facts.Alert);
        Assert.False(facts.Muted);
    }

    [Fact]
    public void AClassInProgress_IsNow()
    {
        var facts = Facts(Item(startsIn: TimeSpan.FromMinutes(-10)));

        Assert.Equal(ClassRowStateKind.Now, facts.State);
        Assert.False(facts.Muted);
    }

    [Fact]
    public void APausedClass_IsPaused_BeatsNow_AndNamesWhenItResumes()
    {
        var resume = Now.AddMinutes(40);

        var facts = Facts(Item(startsIn: TimeSpan.FromMinutes(-10), resume: resume));

        Assert.Equal(ClassRowStateKind.Paused, facts.State);
        Assert.Equal(ClassRowAlertKind.Paused, facts.Alert);
        Assert.Equal(resume, facts.AlertAt);
    }

    [Fact]
    public void APausedClass_WhoseResumeTimeHasPassed_IsStillPaused_ButPromisesNoTimeInThePast()
    {
        var facts = Facts(Item(startsIn: TimeSpan.FromHours(-2), minutes: 180, resume: Now.AddMinutes(-30)));

        Assert.Equal(ClassRowStateKind.Paused, facts.State);
        Assert.Equal(ClassRowAlertKind.None, facts.Alert);
    }

    [Fact]
    public void AMovedClass_ThatHasBegun_IsNoLongerMoved_AndItsAttendanceAlertShows()
    {
        var facts = Facts(Item(startsIn: TimeSpan.FromMinutes(-10), original: Now.AddHours(-3)), alert: true);

        Assert.Equal(ClassRowStateKind.Now, facts.State);
        Assert.Equal(ClassRowAlertKind.MarkAttendance, facts.Alert);
        Assert.False(facts.TimeStruck);
    }

    [Fact]
    public void TheViewersOwnBooking_BeatsCapacity()
    {
        var facts = Facts(Item(bookingId: Guid.NewGuid(), booked: 12));

        Assert.Equal(ClassRowStateKind.Booked, facts.State);
    }

    [Fact]
    public void Capacity_IsBookedOverTotal_AndFullWhenNoSeatIsLeft()
    {
        var open = Facts(Item(capacity: 12, booked: 5));
        var full = Facts(Item(capacity: 12, booked: 12));

        Assert.Equal((ClassRowStateKind.Capacity, 5, 12), (open.State, open.StateFirst, open.StateSecond));
        Assert.Equal(ClassRowStateKind.Full, full.State);
    }

    [Fact]
    public void AnIndividualSession_HasNoCapacityState()
    {
        Assert.Equal(ClassRowStateKind.None, Facts(Item(individual: true, capacity: 1, booked: 0)).State);
    }

    [Fact]
    public void ADraft_IsADraft()
    {
        var item = new DraftItem(Item());

        Assert.Equal(ClassRowStateKind.Draft, Facts(item).State);
    }

    private sealed record DraftItem(IEventFeedItem Inner) : IEventFeedItem
    {
        Guid IFeedItem.Id => Inner.Id;
        string IFeedItem.Title => Inner.Title;
        DateTimeOffset IFeedItem.FeedTime => Inner.FeedTime;
        string? IFeedItem.AccentElement => null;
        FeedItemKind IFeedItem.Kind => FeedItemKind.Schedule;
        DateTimeOffset IEventFeedItem.StartUtc => Inner.StartUtc;
        DateTimeOffset IEventFeedItem.EndUtc => Inner.EndUtc;
        string? IEventFeedItem.InstructorName => Inner.InstructorName;
        string? IEventFeedItem.InstructorPhotoUrl => null;
        string IEventFeedItem.StudioName => Inner.StudioName;
        string? IEventFeedItem.Location => null;
        int IEventFeedItem.CapacityTotal => Inner.CapacityTotal;
        int? IEventFeedItem.CapacityBooked => Inner.CapacityBooked;
        Guid? IEventFeedItem.BookingId => null;
        bool IEventFeedItem.IsDraft => true;
    }

    [Theory]
    [InlineData(ViewerAttendanceMark.Attended, ClassRowStateKind.Attended)]
    [InlineData(ViewerAttendanceMark.Missed, ClassRowStateKind.Missed)]
    [InlineData(ViewerAttendanceMark.Unknown, ClassRowStateKind.Ended)]
    public void APastClassOfTheViewer_SpeaksOfTheirOwnPart(ViewerAttendanceMark mark, ClassRowStateKind expected)
    {
        var facts = Facts(Item(startsIn: TimeSpan.FromHours(-5), bookingId: Guid.NewGuid(), past: mark));

        Assert.Equal(expected, facts.State);
        Assert.True(facts.Muted);
    }

    [Fact]
    public void AHostsPastClass_SaysHowManyCame_OrJustThatItEnded()
    {
        var counted = Facts(Item(startsIn: TimeSpan.FromHours(-5), attended: 9));
        var plain = Facts(Item(startsIn: TimeSpan.FromHours(-5)));

        Assert.Equal((ClassRowStateKind.AttendedCount, 9), (counted.State, counted.StateFirst));
        Assert.Equal(ClassRowStateKind.Ended, plain.State);
    }

    [Fact]
    public void APastClass_WithAnAttendanceAlert_IsNotMuted_AndAsksForIt()
    {
        var facts = Facts(Item(startsIn: TimeSpan.FromHours(-5)), alert: true);

        Assert.Equal(ClassRowAlertKind.MarkAttendance, facts.Alert);
        Assert.False(facts.Muted);
    }

    [Fact]
    public void AMovedClass_ShowsTheStruckOriginalTime_AndSaysWhereItWent()
    {
        var original = Now.AddHours(1);
        var item = Item(startsIn: TimeSpan.FromHours(3), original: original);

        var facts = Facts(item);

        Assert.Equal(ClassRowAlertKind.Moved, facts.Alert);
        Assert.Equal(item.StartUtc, facts.AlertAt);
        Assert.Equal(original, facts.TimeShown);
        Assert.True(facts.TimeStruck);
        Assert.False(facts.TitleStruck);
    }

    [Fact]
    public void AClassMovedAndThenEnded_IsNoLongerMoved()
    {
        var facts = Facts(Item(startsIn: TimeSpan.FromHours(-5), original: Now.AddHours(-8)));

        Assert.Equal(ClassRowAlertKind.None, facts.Alert);
        Assert.False(facts.TimeStruck);
    }

    [Fact]
    public void WhenTwoAlertsApply_PausedBeatsMoved_BeatsAnOpenAction()
    {
        var paused = Facts(Item(startsIn: TimeSpan.FromMinutes(-5), resume: Now.AddMinutes(20), original: Now.AddHours(-1)), alert: true);
        var moved = Facts(Item(original: Now.AddHours(1)), alert: true);

        Assert.Equal(ClassRowAlertKind.Paused, paused.Alert);
        Assert.Equal(ClassRowAlertKind.Moved, moved.Alert);
    }

    [Theory]
    [InlineData(BookingPaymentMark.Paid, new[] { ClassRowMark.PaidMoney })]
    [InlineData(BookingPaymentMark.AwaitingPayment, new[] { ClassRowMark.PendingMoney })]
    [InlineData(BookingPaymentMark.Membership, new[] { ClassRowMark.Membership })]
    [InlineData(BookingPaymentMark.Refunded, new ClassRowMark[0])]
    [InlineData(BookingPaymentMark.None, new ClassRowMark[0])]
    public void TheMarks_FollowThePaymentState(BookingPaymentMark payment, ClassRowMark[] expected) =>
        Assert.Equal(expected, Facts(Item(payment: payment)).Marks);

    [Fact]
    public void AnUnpaidMark_GivesWayOnceTheClassHasEnded()
    {
        Assert.Empty(Facts(Item(startsIn: TimeSpan.FromHours(-5), payment: BookingPaymentMark.AwaitingPayment)).Marks);
        Assert.Equal([ClassRowMark.PaidMoney], Facts(Item(startsIn: TimeSpan.FromHours(-5), payment: BookingPaymentMark.Paid)).Marks);
    }

    [Fact]
    public void ThereAreNeverMoreThanTwoMarks() => Assert.True(Facts(Item(payment: BookingPaymentMark.Paid)).Marks.Count <= 2);

    [Fact]
    public void TheFormatOfAClass_ReachesTheItemFromTheMapper()
    {
        Assert.Equal(ClassFormat.Online, FeedSlotMapper.ParseFormat("Online"));
        Assert.Equal(ClassFormat.Hybrid, FeedSlotMapper.ParseFormat("Hybrid"));
        Assert.Equal(ClassFormat.InPerson, FeedSlotMapper.ParseFormat("InPerson"));
        Assert.Equal(ClassFormat.InPerson, FeedSlotMapper.ParseFormat("a name a later build wrote"));
        Assert.Equal(ClassFormat.InPerson, FeedSlotMapper.ParseFormat("1")); // a number is not a name: Enum.TryParse would have said Online
        Assert.Equal(ClassFormat.InPerson, FeedSlotMapper.ParseFormat("Online, Hybrid"));
    }

    // #7347 / DEC-385 — a class moved after an alarm keeps its place on the day and says «перенесено» until its host chooses a time; its old time is behind it, but
    // it did not end, so it is neither «завершено» nor muted.
    [Fact]
    public void AMovedPendingClass_SaysMoved_EvenWhenItsOldTimeIsBehindIt_AndIsNotMuted()
    {
        var start = Now - TimeSpan.FromHours(3);
        var item = new FeedEventItemDto(Guid.NewGuid(), "Вечірня віньяса", start, start.AddHours(1), "Студія", "Марія Бондар", MovedPending: true);

        var facts = Facts(item);

        Assert.Equal(ClassRowStateKind.MovedPending, facts.State);
        Assert.False(facts.Muted);
        Assert.False(facts.TimeStruck);
    }

    // #7362 / D16-A2 (board MainAlarm) — a running class held by an alarm says «тривога» with its own line, which is not the pause's «продовжимо о …».
    [Fact]
    public void AClassInAnAlarm_SaysAlarm_WithItsOwnLine_NotAPause()
    {
        var start = Now - TimeSpan.FromMinutes(20);
        var item = new FeedEventItemDto(Guid.NewGuid(), "Вечірня віньяса", start, start.AddHours(1), "Студія", "Марія Бондар", InAlarm: true);

        var facts = Facts(item);

        Assert.Equal(ClassRowStateKind.Alarm, facts.State);
        Assert.Equal(ClassRowAlertKind.Alarm, facts.Alert);
        Assert.False(facts.Muted);
    }

    [Fact]
    public void AnAlarmSlotThatHasAlreadyEnded_IsJustEnded()
    {
        var start = Now - TimeSpan.FromHours(3);
        var item = new FeedEventItemDto(Guid.NewGuid(), "Вечірня віньяса", start, start.AddHours(1), "Студія", "Марія Бондар", InAlarm: true);

        var facts = Facts(item);

        Assert.Equal(ClassRowStateKind.Ended, facts.State);
        Assert.Equal(ClassRowAlertKind.None, facts.Alert);
    }

    [Fact]
    public void ACancelledClassInAnAlarm_StaysCancelled()
    {
        var start = Now - TimeSpan.FromMinutes(20);
        var item = new FeedEventItemDto(Guid.NewGuid(), "Вечірня віньяса", start, start.AddHours(1), "Студія", "Марія Бондар", Cancelled: true, InAlarm: true);

        Assert.Equal(ClassRowStateKind.Cancelled, Facts(item).State);
    }

    [Fact]
    public void AClassThatMerelyEnded_IsStillEnded_AndMuted()
    {
        var start = Now - TimeSpan.FromHours(3);
        var item = new FeedEventItemDto(Guid.NewGuid(), "Вечірня віньяса", start, start.AddHours(1), "Студія", "Марія Бондар");

        var facts = Facts(item);

        Assert.Equal(ClassRowStateKind.Ended, facts.State);
        Assert.True(facts.Muted);
    }
}
