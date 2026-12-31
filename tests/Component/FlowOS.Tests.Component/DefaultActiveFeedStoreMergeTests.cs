using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Student;
using Xunit;

namespace FlowOS.Tests.Component;

// #2061 (b3) — «Актуальне» merges own commitments with tracked open slots. The dedup must not let the
// sparse booking projection blank out a tracked slot's instructor/capacity: a booked tracked slot keeps
// its rich projection AND gains the booked badge.
public sealed class DefaultActiveFeedStoreMergeTests
{

    // #2601 — the door to the trust form. While a class you attended still wants your reflection, the
    // reflection row IS that class in the feed: it replaces the plain attended-booking row rather than
    // sitting beside it, so one class never shows twice saying two different things.
    [Fact]
    public void PendingReflection_SupersedesTheAttendedBookingRowForTheSameClass()
    {
        var slotId = Guid.NewGuid();
        var attended = Item(slotId, "Pilates", Now.AddHours(-2), instructor: "Olena", capacity: 10, bookingId: Guid.NewGuid());
        var reflection = new TrustReflectionFeedItem(
            OccurrenceId: Guid.NewGuid(), SlotId: slotId, ClassTitle: "Pilates",
            StudioName: "Demo S5", SealedAt: Now.AddHours(-1));

        var merged = DefaultActiveFeedStore.MergeReflections([attended], [reflection]);

        var item = Assert.Single(merged);
        Assert.Equal(FeedItemKind.Trust, item.Kind);
        Assert.Equal(reflection.OccurrenceId, item.Id);
        Assert.Equal(CalendarEventRole.Attending, item.CalendarRole);
    }

    // #13889 — in the calendar the question stands at the hour of its class, so whoever runs the class would see it twice there.
    [Fact]
    public void InTheCalendar_AClassWithItsOwnRow_IsNotShownAgainAsAQuestion()
    {
        var run = Item(Guid.NewGuid(), "Pilates", Now.AddHours(-2), instructor: "Olena", capacity: 10, bookingId: null);
        var ofIt = new TrustReflectionFeedItem(Guid.NewGuid(), run.Id, "Pilates", "Demo S5", Now.AddHours(-1));
        var attended = new TrustReflectionFeedItem(Guid.NewGuid(), Guid.NewGuid(), "Yoga", "Demo S5", Now.AddHours(-1));

        Assert.Equal([run.Id, attended.OccurrenceId], DefaultActiveFeedStore.OneRowPerClass([run, ofIt, attended]).Select(i => i.Id));
    }

    // A class with nothing pending is ordinary history again — the row comes straight back.
    [Fact]
    public void NoPendingReflection_LeavesTheAttendedRowAlone()
    {
        var slotId = Guid.NewGuid();
        var attended = Item(slotId, "Pilates", Now.AddHours(-2), instructor: "Olena", capacity: 10, bookingId: Guid.NewGuid());

        var merged = DefaultActiveFeedStore.MergeReflections([attended], []);

        Assert.Equal(slotId, Assert.Single(merged).Id);
    }

    // A reflection for a class the feed doesn't carry (its booking fell outside the window) still shows:
    // the question does not depend on the answer row being there.
    [Fact]
    public void PendingReflection_WithNoMatchingRow_StillAppears()
    {
        var reflection = new TrustReflectionFeedItem(
            OccurrenceId: Guid.NewGuid(), SlotId: Guid.NewGuid(), ClassTitle: "Pilates",
            StudioName: "Demo S5", SealedAt: Now.AddHours(-1));

        var merged = DefaultActiveFeedStore.MergeReflections([], [reflection]);

        Assert.Equal(reflection.OccurrenceId, Assert.Single(merged).Id);
    }

    // #8249 (DEC-375) — a student booked ONE class of a followed teacher's series: the feed's «Актуальне» keeps that one (with its richer tracked projection) and none of the rest.
    [Fact]
    public void FeedKeepsOfTheTrackedLeg_OnlyTheClassesTheStudentBooked()
    {
        var booked = Item(Guid.NewGuid(), "Хатха для початківців", Now.AddDays(1), instructor: "Власта", capacity: 12, bookingId: null);
        var next = Item(Guid.NewGuid(), "Хатха для початківців", Now.AddDays(2), instructor: "Власта", capacity: 12, bookingId: null);
        var later = Item(Guid.NewGuid(), "Хатха для початківців", Now.AddDays(3), instructor: "Власта", capacity: 12, bookingId: null);

        var kept = DefaultActiveFeedStore.KeepBookedOnly([booked, next, later], new HashSet<Guid> { booked.Id });

        Assert.Equal(booked.Id, Assert.Single(kept).Id);
        Assert.Equal("Власта", Assert.Single(kept).InstructorName);
    }

    // The instrument must be able to say NO: a student booked on nothing of the followed leg keeps none of it.
    [Fact]
    public void FeedKeepsNothingOfTheTrackedLeg_WhenTheStudentBookedNoneOfIt()
    {
        var one = Item(Guid.NewGuid(), "Хатха", Now.AddDays(1), instructor: "Власта", capacity: 12, bookingId: null);

        Assert.Empty(DefaultActiveFeedStore.KeepBookedOnly([one], new HashSet<Guid>()));
    }

    // #8308 (owner 2026-10-22, 22m) — the calendar of a student is their own relations to classes and nothing they merely follow: the followed people's and spaces' classes come back only through
    // «Роль · Стежу» (not built, #8294). A student who follows teachers and a studio and booked NOTHING has an empty calendar.
    [Fact]
    public void TheCalendarOfAStudent_WhoFollowsAndBookedNothing_IsEmpty()
    {
        var followedByTeacher = Item(Guid.NewGuid(), "Хатха", Now.AddDays(1), instructor: "Власта", capacity: 12, bookingId: null) with { Source = CalendarEventSource.FollowedTeacher };
        var followedByStudio = Item(Guid.NewGuid(), "Вінʼяса", Now.AddDays(2), instructor: "Олена", capacity: 12, bookingId: null) with { Source = CalendarEventSource.FollowedStudio };

        Assert.Empty(DefaultActiveFeedStore.MergeOwnWithBookedTwins([], [followedByTeacher, followedByStudio]));
    }

    // The positive half: the same follows with ONE booking — the booked class shows once, as the student's own (it keeps the richer tracked projection), and the other followed class stays out.
    [Fact]
    public void TheCalendarOfAStudent_WhoFollowsAndBookedOneClass_HoldsThatClassAsTheirOwn_AndNothingElseFollowed()
    {
        var bookedSlot = Guid.NewGuid();
        var trackedBooked = Item(bookedSlot, "Хатха", Now.AddDays(1), instructor: "Власта", capacity: 12, bookingId: null) with { Source = CalendarEventSource.FollowedTeacher };
        var trackedOther = Item(Guid.NewGuid(), "Хатха", Now.AddDays(2), instructor: "Власта", capacity: 12, bookingId: null) with { Source = CalendarEventSource.FollowedTeacher };
        var commitment = Item(bookedSlot, "Хатха", Now.AddDays(1), instructor: null, capacity: 0, bookingId: Guid.NewGuid());

        var merged = Assert.Single(DefaultActiveFeedStore.MergeOwnWithBookedTwins([commitment], [trackedBooked, trackedOther]));

        Assert.Equal(bookedSlot, merged.Id);
        Assert.Equal(CalendarEventSource.Own, merged.CalendarSource);
        Assert.Equal("Власта", merged.InstructorName);
    }

    // #9384 — the followed legs are read only when a booking could give them a twin to keep. The gate and the merge must agree: whatever the gate skips, the merge would have dropped.
    [Fact]
    public void TheFollowedLegs_AreSkipped_ExactlyWhenTheMergeWouldKeepNoneOfThem()
    {
        var followed = Item(Guid.NewGuid(), "Хатха", Now.AddDays(1), instructor: "Власта", capacity: 12, bookingId: null) with { Source = CalendarEventSource.FollowedTeacher };
        var ownedNotBooked = Item(Guid.NewGuid(), "Йога", Now.AddDays(2), instructor: null, capacity: 0, bookingId: null);

        Assert.False(DefaultActiveFeedStore.TrackedLegIsNeeded([]));
        Assert.False(DefaultActiveFeedStore.TrackedLegIsNeeded([ownedNotBooked]));
        Assert.Equal(
            DefaultActiveFeedStore.MergeOwnWithBookedTwins([ownedNotBooked], []).Select(i => i.Id),
            DefaultActiveFeedStore.MergeOwnWithBookedTwins([ownedNotBooked], [followed]).Select(i => i.Id));
    }

    // The positive half: with a booking the gate opens, and the twin the merge keeps is exactly what would be lost by skipping.
    [Fact]
    public void TheFollowedLegs_AreRead_WhenAClassIsBooked_BecauseItsTwinIsKept()
    {
        var slot = Guid.NewGuid();
        var followed = Item(slot, "Хатха", Now.AddDays(1), instructor: "Власта", capacity: 12, bookingId: null) with { Source = CalendarEventSource.FollowedTeacher };
        var booked = Item(slot, "Хатха", Now.AddDays(1), instructor: null, capacity: 0, bookingId: Guid.NewGuid());

        Assert.True(DefaultActiveFeedStore.TrackedLegIsNeeded([booked]));
        Assert.Equal("Власта", Assert.Single(DefaultActiveFeedStore.MergeOwnWithBookedTwins([booked], [followed])).InstructorName);
        Assert.Null(Assert.Single(DefaultActiveFeedStore.MergeOwnWithBookedTwins([booked], [])).InstructorName);
    }

    // The wiring: the loader has no switch that brings the followed classes back (#8308) — a flag with a default would be the way the calendar silently showed them again.
    [Fact]
    public void TheActualLoader_HasNoSwitchForFollowedClasses()
    {
        var parameters = typeof(DefaultActiveFeedStore)
            .GetMethod("ActualLoader", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetParameters();

        Assert.NotEmpty(parameters);   // the positive half: the method is found and read
        Assert.DoesNotContain(parameters, p => p.Name!.Contains("Followed", StringComparison.OrdinalIgnoreCase));
    }

    private static readonly DateTimeOffset Now = new(2026, 7, 6, 12, 0, 0, TimeSpan.Zero);

    // #2100 — «Актуальне» is role-scoped by the active facet: teacher → own led classes, host → own
    // studio events, student → own bookings ∪ tracked. ResolveRoles adds only the active facet's role.
    [Fact]
    public void ActualFacet_IsScopedToTheActiveRole()
    {
        Assert.Equal(FeedRole.Student, DefaultActiveFeedStore.ResolveActualFacet([FlowOSRoles.Student], hasTenant: false));
        Assert.Equal(FeedRole.Teacher, DefaultActiveFeedStore.ResolveActualFacet([FlowOSRoles.Student, FlowOSRoles.Teacher], hasTenant: true));
        Assert.Equal(FeedRole.Host, DefaultActiveFeedStore.ResolveActualFacet([FlowOSRoles.Student, FlowOSRoles.Host], hasTenant: true));
        // Host without a tenant context can't scope a studio feed → falls back to the student aggregate.
        Assert.Equal(FeedRole.Student, DefaultActiveFeedStore.ResolveActualFacet([FlowOSRoles.Student, FlowOSRoles.Host], hasTenant: false));
    }

    [Fact]
    public void BookedTrackedSlot_KeepsInstructorAndCapacity_AndGainsBookingBadge()
    {
        var slotId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        // Tracked: rich (instructor + capacity), no booking. Commitment: same slot, sparse, has booking.
        var tracked = Item(slotId, "Vinyasa", Now.AddDays(1), instructor: "Olena", capacity: 12, bookingId: null);
        var commitment = Item(slotId, "Vinyasa", Now.AddDays(1), instructor: null, capacity: 0, bookingId: bookingId);

        var merged = DefaultActiveFeedStore.MergeActual([commitment], [tracked]);

        var item = Assert.Single(merged);
        Assert.Equal(bookingId, item.BookingId);       // booked badge preserved
        Assert.Equal("Olena", item.InstructorName);    // rich instructor NOT blanked by the sparse booking
        Assert.Equal(12, item.CapacityTotal);
    }

    // #13667 — the twin keeps what only the person's own row knows: the payment mark and who of their children is booked.
    [Fact]
    public void BookedTrackedSlot_KeepsThePaymentMark_AndTheBookedChildren()
    {
        var slotId = Guid.NewGuid();
        var tracked = Item(slotId, "Vinyasa", Now.AddDays(1), instructor: "Olena", capacity: 12, bookingId: null);
        var commitment = new FlowOS.Web.Feed.FeedEventItemDto(
            slotId, "Vinyasa", Now.AddDays(1), Now.AddDays(1).AddHours(1), "Studio", string.Empty, BookingId: Guid.NewGuid(),
            PaymentMark: FlowOS.Web.Components.Shared.BookingPaymentMark.Membership, BookedChildren: ["Марко"], BookedChildOnly: true);

        var item = Assert.Single(DefaultActiveFeedStore.MergeActual([commitment], [tracked]));

        Assert.Equal(FlowOS.Web.Components.Shared.BookingPaymentMark.Membership, item.PaymentMark);
        Assert.Equal(["Марко"], item.BookedChildren!);
        Assert.True(item.BookedChildOnly);
        Assert.Equal("Olena", item.InstructorName);
    }

    // #8147 — a class the person WAITS for that is also a tracked (followed) slot keeps the tracked projection and gains the place, with no booking; a queued class nobody tracks stands alone.
    [Fact]
    public void AQueuedTrackedSlot_KeepsTheTrackedProjection_AndGainsThePlace_WithNoBooking()
    {
        var slotId = Guid.NewGuid();
        var tracked = Item(slotId, "Vinyasa", Now.AddDays(1), instructor: "Olena", capacity: 12, bookingId: null);
        var queued = Item(slotId, "Vinyasa", Now.AddDays(1), instructor: null, capacity: 0, bookingId: null, place: 3);

        var merged = Assert.Single(DefaultActiveFeedStore.MergeActual([queued], [tracked]));

        Assert.Equal(3, merged.ViewerQueuePlace);
        Assert.Null(merged.BookingId);
        Assert.Equal("Olena", merged.InstructorName);
        Assert.Equal(12, merged.CapacityTotal);

        var alone = Assert.Single(DefaultActiveFeedStore.MergeActual([queued], []));
        Assert.Equal(3, alone.ViewerQueuePlace);
    }

    // 22m / DEC-377 — «Роль · Стежу»: the followed people's and the followed spaces' classes are merged by class (a class both edges reach shows once) and stamped Following.
    [Fact]
    public void MergeFollowed_StampsFollowing_AndAClassBothEdgesReachShowsOnce()
    {
        var shared = Guid.NewGuid();
        var byPerson = new DiscoverySlotFeedItemDto(shared, "Yin", Now.AddDays(1), Now.AddDays(1).AddHours(1), "Studio", "studio", "Ira", 10, null, null, null, CalendarSource: CalendarEventSource.FollowedTeacher);
        var bySpace = byPerson with { CalendarSource = CalendarEventSource.FollowedStudio };
        var other = new DiscoverySlotFeedItemDto(Guid.NewGuid(), "Hatha", Now.AddDays(2), Now.AddDays(2).AddHours(1), "Studio", "studio", "Ira", 10, null, null, null, CalendarSource: CalendarEventSource.FollowedStudio);

        var merged = DefaultActiveFeedStore.MergeFollowed([byPerson], [bySpace, other]);

        Assert.Equal(2, merged.Count);
        Assert.All(merged, i => Assert.Equal(CalendarEventRole.Following, ((IEventFeedItem)i).CalendarRole));
        Assert.Equal(CalendarEventSource.FollowedTeacher, merged.Single(i => i.Id == shared).CalendarSource);
        Assert.Null(byPerson.Role);
    }

    // #6962 — the leg a tracked row came from is its calendar source; a booked twin is a commitment (Own).
    [Fact]
    public void WithSource_StampsOnlyTheTrackedSlotShapes_AndABookedTwinReturnsToOwn()
    {
        var slotId = Guid.NewGuid();
        var teacherRow = new StudentFeedItemDto(slotId, "Vinyasa", Now.AddDays(1), Now.AddDays(1).AddHours(1), "Studio", "Olena");
        var studioRow = new DiscoverySlotFeedItemDto(
            Guid.NewGuid(), "Hatha", Now.AddDays(2), Now.AddDays(2).AddHours(1), "Studio", "studio", "Ira", 10, null, null, null);

        var stamped = DefaultActiveFeedStore.WithSource([teacherRow], CalendarEventSource.FollowedTeacher).Single();
        var stampedStudio = DefaultActiveFeedStore.WithSource([studioRow], CalendarEventSource.FollowedStudio).Single();
        Assert.Equal(CalendarEventSource.FollowedTeacher, stamped.CalendarSource);
        Assert.Equal(CalendarEventSource.FollowedStudio, stampedStudio.CalendarSource);
        Assert.Equal(CalendarEventSource.Own, teacherRow.CalendarSource);

        var commitment = Item(slotId, "Vinyasa", Now.AddDays(1), instructor: null, capacity: 0, bookingId: Guid.NewGuid());
        var merged = Assert.Single(DefaultActiveFeedStore.MergeActual([commitment], [stamped]));
        Assert.Equal(CalendarEventSource.Own, merged.CalendarSource);

        var openOnly = Assert.Single(DefaultActiveFeedStore.MergeActual([], [stamped]));
        Assert.Equal(CalendarEventSource.FollowedTeacher, openOnly.CalendarSource);
    }

    // #3288 — two CONFIRMED bookings on one slot killed the whole «Актуальне»: the merge keyed a
    // Dictionary by slot id, so the duplicate threw ArgumentException before the .DistinctBy on the very
    // next line could dedupe it — and this merge is the one step in ActualAsync that is NOT wrapped in
    // SafeLoadAsync, so the screen went to «Не вдалося завантажити події» and stayed there. Reproduced
    // live as s8.student1@demo.flowos.ua; the state is creatable because the duplicate guard is
    // check-then-act with no unique index behind it.
    [Fact]
    public void TwoBookingsOnOneSlot_RenderOnce_InsteadOfKillingTheFeed()
    {
        var slotId = Guid.NewGuid();
        var first = Item(slotId, "Vinyasa", Now.AddDays(1), instructor: null, capacity: 0, bookingId: Guid.NewGuid());
        var second = Item(slotId, "Vinyasa", Now.AddDays(1), instructor: null, capacity: 0, bookingId: Guid.NewGuid());

        var merged = DefaultActiveFeedStore.MergeActual([first, second], []);

        Assert.Equal(slotId, Assert.Single(merged).Id);
    }

    // The same collision reached through the tracked half: the duplicate commitment must still not throw,
    // and the tracked slot must keep its rich projection and gain a booking badge.
    [Fact]
    public void TwoBookingsOnOneTrackedSlot_KeepTheRichProjection_AndDoNotThrow()
    {
        var slotId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var tracked = Item(slotId, "Vinyasa", Now.AddDays(1), instructor: "Olena", capacity: 12, bookingId: null);
        var first = Item(slotId, "Vinyasa", Now.AddDays(1), instructor: null, capacity: 0, bookingId: bookingId);
        var second = Item(slotId, "Vinyasa", Now.AddDays(1), instructor: null, capacity: 0, bookingId: Guid.NewGuid());

        var merged = DefaultActiveFeedStore.MergeActual([first, second], [tracked]);

        var item = Assert.Single(merged);
        Assert.Equal("Olena", item.InstructorName);
        Assert.NotNull(item.BookingId);
    }

    [Fact]
    public void OwnBookingWithNoTrackedTwin_StillAppears()
    {
        var pastAttended = Item(Guid.NewGuid(), "Past Class", Now.AddDays(-2), instructor: null, capacity: 0, bookingId: Guid.NewGuid());

        var merged = DefaultActiveFeedStore.MergeActual([pastAttended], []);

        Assert.Equal("Past Class", Assert.Single(merged).Title);
    }

    [Fact]
    public void TrackedSlotNotBooked_AppearsUnbooked()
    {
        var open = Item(Guid.NewGuid(), "Open Slot", Now.AddDays(1), instructor: "Ihor", capacity: 8, bookingId: null);

        var merged = DefaultActiveFeedStore.MergeActual([], [open]);

        Assert.Null(Assert.Single(merged).BookingId);
    }

    // #2188 (TRC-FOLLOW-001) — the «відстежувані» leg and the «Мої вчителі» leg both read FollowEdge
    // (the student→teacher edge was retired in #2191). A followed teacher's slot therefore arrives from
    // two tracked legs; MergeActual must dedup it to one item so it never double-renders in Актуальне.
    [Fact]
    public void SameSlotFromTwoTrackedLegs_DedupsToOne()
    {
        var slotId = Guid.NewGuid();
        var fromTeacherLeg = Item(slotId, "Vinyasa", Now.AddDays(1), instructor: "Olena", capacity: 12, bookingId: null);
        var fromFollowedActorLeg = Item(slotId, "Vinyasa", Now.AddDays(1), instructor: "Olena", capacity: 12, bookingId: null);

        var merged = DefaultActiveFeedStore.MergeActual([], [fromTeacherLeg, fromFollowedActorLeg]);

        Assert.Equal(slotId, Assert.Single(merged).Id);
    }

    // #6520 — a practitioner's own venue-less slot (SlotOwner.Practitioner, no booking) must fold into
    // the student-facet «Актуальне» commitments even though it was never booked and carries no BookingId.
    [Fact]
    public void MergeOwnedSlots_FoldsOwnedSlotIntoStudentCommitments()
    {
        var studentCommitments = new[] { Item(Guid.NewGuid(), "Booked Class", Now.AddDays(1), instructor: "Olena", capacity: 10, bookingId: Guid.NewGuid()) };
        var ownedSlot = Item(Guid.NewGuid(), "My Venue-less Class", Now.AddDays(2), instructor: null, capacity: 5, bookingId: null);

        var merged = DefaultActiveFeedStore.MergeOwnedSlots(studentCommitments, [ownedSlot]);

        Assert.Equal(2, merged.Count);
        Assert.Contains(merged, i => i.Title == "My Venue-less Class");
        Assert.Contains(merged, i => i.Title == "Booked Class");
    }

    // The same slot id showing up on both legs (should not happen — you don't book your own class — but
    // the dedup is free insurance) collapses to one row rather than rendering twice.
    [Fact]
    public void MergeOwnedSlots_DedupsBySlotId()
    {
        var slotId = Guid.NewGuid();
        var studentSide = Item(slotId, "Same Slot", Now.AddDays(1), instructor: "Olena", capacity: 10, bookingId: Guid.NewGuid());
        var ownedSide = Item(slotId, "Same Slot", Now.AddDays(1), instructor: null, capacity: 10, bookingId: null);

        var merged = DefaultActiveFeedStore.MergeOwnedSlots([studentSide], [ownedSide]);

        Assert.Equal(slotId, Assert.Single(merged).Id);
    }

    // #2937 — the calendar is an ALLOWLIST of the three time-axis event roles; every other cell is a
    // person/payment/document/relationship, not an event at an instant, and must be kept off the calendar
    // or its row masquerades as an event and opens «event not found» (the «Практики»/Practitioners leak).
    // Enumerating EVERY FeedRole guards the whole class: a new non-event cell added later fails here unless
    // it is also excluded — a denylist would have silently let it through, which is how #2937 happened.
    [Fact]
    public void IsCalendarEventRole_IsExactlyTheThreeTimeAxisGroups()
    {
        foreach (var role in Enum.GetValues<FeedRole>())
        {
            var isEvent = role is FeedRole.Student or FeedRole.Teacher or FeedRole.Host;
            Assert.Equal(isEvent, DefaultActiveFeedStore.IsCalendarEventRole(role));
        }

        // The specific #2937 regression: the «Практики» person-cell must never reach the calendar.
        Assert.False(DefaultActiveFeedStore.IsCalendarEventRole(FeedRole.Practitioners));
    }

    // #13540 (DEC-395, D52-N1, D13-N5; replaces the per-role projection of #7193): a space owner or a teacher sees what they run AND their own bookings elsewhere, each row with its own role.
    [Fact]
    public async Task TheActualOfACreator_HoldsWhatTheyRun_AndTheirOwnBookingsElsewhere()
    {
        var mine = Class("Own space", bookingId: null);
        var taught = Class("Taught elsewhere", bookingId: null);
        var booked = Class("Booked elsewhere", bookingId: Guid.NewGuid());

        var actual = await DefaultActiveFeedStore.CreatorActualAsync(
            host: () => Rows(mine), teaching: () => Rows(taught), personal: () => Rows(booked, taught), enrich: Task.FromResult);
        var stamped = DefaultActiveFeedStore.WithRole(actual, FeedRole.Student).Cast<FeedEventItemDto>().ToDictionary(i => i.SlotId, i => i.Role);

        Assert.Equal(3, actual.Count);
        Assert.Equal(CalendarEventRole.OwnSpace, stamped[mine.SlotId]);
        Assert.Equal(CalendarEventRole.Teaching, stamped[taught.SlotId]);
        Assert.Equal(CalendarEventRole.Attending, stamped[booked.SlotId]);
    }

    [Fact]
    public async Task AClassTheCreatorRunsAndAlsoBooked_ShowsOnce_AsTheOneTheyRun()
    {
        var run = Class("Own space", bookingId: null);
        var bookedTwin = run with { BookingId = Guid.NewGuid() };

        var actual = await DefaultActiveFeedStore.CreatorActualAsync(
            host: () => Rows(run), teaching: () => Rows(), personal: () => Rows(bookedTwin), enrich: Task.FromResult);

        Assert.Null(Assert.Single(actual).BookingId);
    }

    private static FeedEventItemDto Class(string title, Guid? bookingId) =>
        new(Guid.NewGuid(), title, Now.AddDays(1), Now.AddDays(1).AddHours(1), "Studio", "Olena", BookingId: bookingId);

    private static Task<IReadOnlyList<IEventFeedItem>> Rows(params IEventFeedItem[] items) => Task.FromResult<IReadOnlyList<IEventFeedItem>>(items);

    private static TestItem Item(Guid id, string title, DateTimeOffset start, string? instructor, int capacity, Guid? bookingId, int? place = null)
        => new(id, title, start, start.AddHours(1), "Studio", instructor, capacity, bookingId) { Place = place };

    private sealed record TestItem(
        Guid Id, string Title, DateTimeOffset StartUtc, DateTimeOffset EndUtc,
        string StudioName, string? Instructor, int CapacityTotal, Guid? BookingId) : IEventFeedItem
    {
        public int? Place { get; init; }
        public CalendarEventSource Source { get; init; }
        CalendarEventSource IEventFeedItem.CalendarSource => Source;
        int? IEventFeedItem.ViewerQueuePlace => Place;
        DateTimeOffset IFeedItem.FeedTime => StartUtc;
        string? IFeedItem.AccentElement => null;
        FeedItemKind IFeedItem.Kind => FeedItemKind.Schedule;
        string? IEventFeedItem.InstructorName => Instructor;
        string? IEventFeedItem.InstructorPhotoUrl => null;
        string? IEventFeedItem.Location => null;
        int? IEventFeedItem.CapacityBooked => null;
    }
}
