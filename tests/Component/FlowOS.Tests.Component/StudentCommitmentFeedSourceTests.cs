using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Payments;
using FlowOS.Web.Profile;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #2061 (b3) — «Актуальне» is a commitment aggregate: a student's OWN bookings ARE their commitments.
// The source unions confirmed-future (upcoming) with past-attended (history minus cancellations),
// windowed and deduped, so Актуальне gains a real past-week half below «зараз».
public sealed class StudentCommitmentFeedSourceTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 6, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Commitments_UnionUpcomingAndPastAttended_ConfirmedOnly_WithinWindow()
    {
        var pastAttended = Booking("Past Vinyasa", Now.AddDays(-2), "Confirmed");
        var cancelled = Booking("Cancelled Pilates", Now.AddDays(-1), "Cancelled");
        var pastRequested = Booking("Never Confirmed", Now.AddDays(-3), "Requested"); // requested, never accepted
        var farPast = Booking("Old Class", Now.AddDays(-30), "Confirmed"); // outside now-7 window
        var upcomingA = Booking("Tomorrow Yoga", Now.AddDays(1), "Confirmed");
        var upcomingB = Booking("Later Yoga", Now.AddDays(3), "Confirmed");

        var source = new StudentCommitmentFeedSource(new FakeBookingClient
        {
            Upcoming = [upcomingA, upcomingB],
            History = [pastAttended, cancelled, pastRequested, farPast],
        }, new FakeAttendanceProjectionClient(), Avatars(), PaymentMarks());

        var items = await source.GetAsync(new PlatformActorId(Guid.NewGuid()), Now.AddDays(-7), Now.AddDays(7));

        var titles = items.Select(i => i.Title).ToHashSet();
        Assert.Equal(3, items.Count);
        Assert.Contains("Tomorrow Yoga", titles);
        Assert.Contains("Later Yoga", titles);
        Assert.Contains("Past Vinyasa", titles);
        Assert.DoesNotContain("Cancelled Pilates", titles);  // cancelled is no longer a commitment
        Assert.DoesNotContain("Never Confirmed", titles);    // past Requested never attended → not a commitment
        Assert.DoesNotContain("Old Class", titles);          // outside the ±7d window
    }

    // #8134 — the student's own rows are built from EnrichedBookingDto, which now carries the slot's facts; the class row needs them for the online mark, «пауза» and
    // «Перенесено на …» (D13-R3), and a cancelled CLASS is not the same as a cancelled booking.
    [Fact]
    public async Task TheSlotsFormat_Resume_OriginalStart_AndCancellation_ReachTheStudentsRow()
    {
        var original = Now.AddDays(1).AddHours(-3);
        var resume = Now.AddDays(1).AddMinutes(20);
        var booked = Booking("Online Flow", Now.AddDays(1), "Confirmed") with
        {
            Format = "Online",
            OriginalStart = original,
            ResumeAtUtc = resume,
            SlotCancelled = true,
        };
        var source = new StudentCommitmentFeedSource(new FakeBookingClient { Upcoming = [booked] }, new FakeAttendanceProjectionClient(), Avatars(), PaymentMarks());

        var item = Assert.Single(await source.GetAsync(new PlatformActorId(Guid.NewGuid()), Now.AddDays(-7), Now.AddDays(7)));

        Assert.Equal(FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Online, item.ClassFormat);
        Assert.Equal(original, item.OriginalStartUtc);
        Assert.Equal(resume, item.ResumeAtUtc);
        Assert.True(item.IsCancelled);
    }

    // DEC-255 D21-S6 (#7432, board SubstStudent): a class whose leader was replaced says so on the student's own row, and a plain one does not.
    [Fact]
    public async Task AReplacedLeader_ReachesTheStudentsRow_AndAPlainClassDoesNot()
    {
        var replaced = Booking("Replaced", Now.AddDays(1), "Confirmed") with { LeaderReplaced = true };
        var plain = Booking("Plain", Now.AddDays(2), "Confirmed");
        var source = new StudentCommitmentFeedSource(new FakeBookingClient { Upcoming = [replaced, plain] }, new FakeAttendanceProjectionClient(), Avatars(), PaymentMarks());

        var items = await source.GetAsync(new PlatformActorId(Guid.NewGuid()), Now.AddDays(-7), Now.AddDays(7));

        Assert.True(items.Single(i => i.Title == "Replaced").LeaderReplaced);
        Assert.False(items.Single(i => i.Title == "Plain").LeaderReplaced);
    }

    [Fact]
    public async Task AClassInAnAlarm_ReachesTheStudentsRow_AndAPlainOneDoesNot()
    {
        var alarmed = Booking("Vinyasa", Now.AddMinutes(-10), "Confirmed") with { SlotInAlarm = true };
        var plain = Booking("Hatha", Now.AddDays(1), "Confirmed");
        var source = new StudentCommitmentFeedSource(new FakeBookingClient { Upcoming = [alarmed, plain] }, new FakeAttendanceProjectionClient(), Avatars(), PaymentMarks());

        var items = (await source.GetAsync(new PlatformActorId(Guid.NewGuid()), Now.AddDays(-7), Now.AddDays(7))).Cast<FeedEventItemDto>().ToList();

        Assert.True(items.Single(i => i.Title == "Vinyasa").InAlarm);
        Assert.False(items.Single(i => i.Title == "Hatha").InAlarm);
    }

    [Fact]
    public async Task APlainBooking_CarriesNoSlotFacts()
    {
        var source = new StudentCommitmentFeedSource(new FakeBookingClient { Upcoming = [Booking("Plain", Now.AddDays(1), "Confirmed")] }, new FakeAttendanceProjectionClient(), Avatars(), PaymentMarks());

        var item = Assert.Single(await source.GetAsync(new PlatformActorId(Guid.NewGuid()), Now.AddDays(-7), Now.AddDays(7)));

        Assert.Equal(FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson, item.ClassFormat);
        Assert.Null(item.OriginalStartUtc);
        Assert.Null(item.ResumeAtUtc);
        Assert.False(item.IsCancelled);
    }

    [Fact]
    public async Task Commitment_CarriesBookingId_SoTheCardShowsBooked()
    {
        var booked = Booking("Booked Flow", Now.AddDays(1), "Confirmed");
        var source = new StudentCommitmentFeedSource(new FakeBookingClient { Upcoming = [booked] }, new FakeAttendanceProjectionClient(), Avatars(), PaymentMarks());

        var items = await source.GetAsync(new PlatformActorId(Guid.NewGuid()), Now.AddDays(-7), Now.AddDays(7));

        Assert.Equal(booked.BookingId, Assert.Single(items).BookingId);
    }

    // #12800 — a booking the payments read says is paid at the place carries that on its row; one the read does not name does not.
    [Fact]
    public async Task Commitment_CarriesThatItIsPaidAtThePlaceOnly()
    {
        var onSite = Booking("Paid at the place", Now.AddDays(1), "Confirmed");
        var online = Booking("Paid on screen", Now.AddDays(2), "Confirmed");
        var client = Substitute.For<IBookingPaymentMarkClient>();
        client
            .ReadManyAsync(Arg.Any<IReadOnlyList<(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId TenantId, Guid BookingId, bool IsFromMembership)>>(), Arg.Any<CancellationToken>())
            .Returns(new BookingPaymentRead(new Dictionary<Guid, BookingPaymentMark>(), new Dictionary<Guid, BookingPaymentDue>(), new HashSet<Guid> { onSite.BookingId }));
        var source = new StudentCommitmentFeedSource(new FakeBookingClient { Upcoming = [onSite, online] }, new FakeAttendanceProjectionClient(), Avatars(), client);

        var items = await source.GetAsync(new PlatformActorId(Guid.NewGuid()), Now.AddDays(-7), Now.AddDays(7));

        Assert.True(items.Single(i => i.BookingId == onSite.BookingId).PayOnSiteOnly);
        Assert.False(items.Single(i => i.BookingId == online.BookingId).PayOnSiteOnly);
    }

    [Fact]
    public async Task DuplicateBooking_AcrossUpcomingAndHistory_IsDeduped()
    {
        var dupe = Booking("Straddler", Now.AddDays(1), "Confirmed");
        var source = new StudentCommitmentFeedSource(new FakeBookingClient
        {
            Upcoming = [dupe],
            History = [dupe],
        }, new FakeAttendanceProjectionClient(), Avatars(), PaymentMarks());

        var items = await source.GetAsync(new PlatformActorId(Guid.NewGuid()), Now.AddDays(-7), Now.AddDays(7));

        Assert.Single(items);
    }

    // #3110 — the viewer's own participation on a PAST booked class is projected from the sealed
    // occurrence's part keyed by THEIR actor, never from BookingId. A control future row proves the mark
    // only applies to past rows.
    [Fact]
    public async Task PastBooked_ProjectsViewerOwnMark_FromTheSealedOccurrence_NotBookingId()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var tenant = Guid.NewGuid();
        var attendedSlot = Guid.NewGuid();
        var missedSlot = Guid.NewGuid();
        var unsealedSlot = Guid.NewGuid();

        var attended = BookingIn(tenant, attendedSlot, "Attended Class", DateTimeOffset.UtcNow.AddDays(-2));
        var missed = BookingIn(tenant, missedSlot, "Missed Class", DateTimeOffset.UtcNow.AddDays(-2));
        var unsealed = BookingIn(tenant, unsealedSlot, "Unsealed Class", DateTimeOffset.UtcNow.AddDays(-2));
        var future = BookingIn(tenant, Guid.NewGuid(), "Future Class", DateTimeOffset.UtcNow.AddDays(2));

        var attendance = new FakeAttendanceProjectionClient();
        attendance.Seal(attendedSlot, (actor.Value, PartFulfilment.Present));
        attendance.Seal(missedSlot, (actor.Value, PartFulfilment.NotFulfilled));
        // unsealedSlot: deliberately NOT sealed → NotSealed → Unknown → «Відбулося», never Missed.

        var source = new StudentCommitmentFeedSource(
            new FakeBookingClient { History = [attended, missed, unsealed], Upcoming = [future] }, attendance, Avatars(), PaymentMarks());

        var items = (await source.GetAsync(actor, DateTimeOffset.UtcNow.AddDays(-7), DateTimeOffset.UtcNow.AddDays(7)))
            .Cast<FeedEventItemDto>().ToDictionary(i => i.Title, i => i.PastMark);

        Assert.Equal(ViewerAttendanceMark.Attended, items["Attended Class"]);
        Assert.Equal(ViewerAttendanceMark.Missed, items["Missed Class"]);
        Assert.Equal(ViewerAttendanceMark.Unknown, items["Unsealed Class"]);   // never-sealed ≠ missed
        Assert.Equal(ViewerAttendanceMark.Unknown, items["Future Class"]);     // not past → no mark
    }

    // A sealed class the viewer did NOT attend as this actor: the part is keyed by a DIFFERENT subject, so
    // MarkFor(theViewer) finds nothing → Unknown. Proves the mark is per-actor, not per-slot.
    [Fact]
    public async Task PastBooked_MarkIsKeyedByViewerActor_NotJustTheSlotBeingSealed()
    {
        var viewer = new PlatformActorId(Guid.NewGuid());
        var someoneElse = Guid.NewGuid();
        var tenant = Guid.NewGuid();
        var slot = Guid.NewGuid();

        var booking = BookingIn(tenant, slot, "Shared Class", DateTimeOffset.UtcNow.AddDays(-2));
        var attendance = new FakeAttendanceProjectionClient();
        attendance.Seal(slot, (someoneElse, PartFulfilment.Present));   // sealed, but not for the viewer

        var source = new StudentCommitmentFeedSource(new FakeBookingClient { History = [booking] }, attendance, Avatars(), PaymentMarks());
        var item = Assert.Single(await source.GetAsync(viewer, DateTimeOffset.UtcNow.AddDays(-7), DateTimeOffset.UtcNow.AddDays(7)));

        Assert.Equal(ViewerAttendanceMark.Unknown, ((FeedEventItemDto)item).PastMark);
    }

    // #5565 — a student's own booked class carried neither the instructor's name nor their face; this
    // client never resolved the slot's instructor at all. Paired on purpose: "the photo is set" passes
    // just as well on a source that sets it unconditionally, so it comes with the case that must come
    // back empty (same discipline as FeedSlotMapperFaceTests).
    [Fact]
    public async Task BookedClass_InstructorWithAFace_ReachesTheRow()
    {
        var teacher = Guid.NewGuid();
        var booked = BookingWithInstructor(Now.AddDays(1), teacher, "Маргарита");
        var source = new StudentCommitmentFeedSource(
            new FakeBookingClient { Upcoming = [booked] },
            new FakeAttendanceProjectionClient(),
            Avatars(new Dictionary<Guid, string> { [teacher] = "p.3fcb2708.ea008cd5" }),
            PaymentMarks());

        var item = (FeedEventItemDto)Assert.Single(await source.GetAsync(new PlatformActorId(Guid.NewGuid()), Now.AddDays(-7), Now.AddDays(7)));

        Assert.Equal("Маргарита", item.InstructorDisplayName);
        Assert.Equal("p.3fcb2708.ea008cd5", item.InstructorPhotoUrl);
    }

    [Fact]
    public async Task BookedClass_InstructorWithNoFace_LeavesTheRowWithout()
    {
        var teacher = Guid.NewGuid();
        var booked = BookingWithInstructor(Now.AddDays(1), teacher, "Маргарита");
        var source = new StudentCommitmentFeedSource(
            new FakeBookingClient { Upcoming = [booked] }, new FakeAttendanceProjectionClient(), Avatars(), PaymentMarks());

        var item = (FeedEventItemDto)Assert.Single(await source.GetAsync(new PlatformActorId(Guid.NewGuid()), Now.AddDays(-7), Now.AddDays(7)));

        Assert.Null(item.InstructorPhotoUrl);
    }

    // #5622 — a membership-drawn booking gets Membership without ever asking the payment-mark client
    // about it: MembershipId is passed through, but the client's own contract (BookingPaymentMarkClient)
    // is what resolves it — this test only pins that the flag reaches the client faithfully, matching
    // whatever the client returns for it, since GetAsync's own PaymentMarks() fake is the seam.
    [Fact]
    public async Task Commitment_CarriesMembershipId_WhenSeatWasDrawnFromOne()
    {
        var membershipId = Guid.NewGuid();
        var booked = Booking("Membership Flow", Now.AddDays(1), "Confirmed") with { MembershipId = membershipId };
        var marks = new Dictionary<Guid, BookingPaymentMark> { [booked.BookingId] = BookingPaymentMark.Membership };
        var source = new StudentCommitmentFeedSource(
            new FakeBookingClient { Upcoming = [booked] }, new FakeAttendanceProjectionClient(), Avatars(), PaymentMarks(marks));

        var item = (FeedEventItemDto)Assert.Single(await source.GetAsync(new PlatformActorId(Guid.NewGuid()), Now.AddDays(-7), Now.AddDays(7)));

        Assert.Equal(BookingPaymentMark.Membership, item.PaymentMark);
    }

    // A row the payment-mark client did not return anything for falls back to None (not booked / free),
    // never to a stale or default-guessed state — GetValueOrDefault's own contract.
    [Fact]
    public async Task Commitment_WithNoPaymentMarkEntry_DefaultsToNone()
    {
        var booked = Booking("Free Flow", Now.AddDays(1), "Confirmed");
        var source = new StudentCommitmentFeedSource(
            new FakeBookingClient { Upcoming = [booked] }, new FakeAttendanceProjectionClient(), Avatars(), PaymentMarks());

        var item = (FeedEventItemDto)Assert.Single(await source.GetAsync(new PlatformActorId(Guid.NewGuid()), Now.AddDays(-7), Now.AddDays(7)));

        Assert.Equal(BookingPaymentMark.None, item.PaymentMark);
    }

    [Fact]
    public async Task Commitment_WithAwaitingPaymentMark_CarriesItThrough()
    {
        var booked = Booking("Unpaid Flow", Now.AddDays(1), "Confirmed");
        var marks = new Dictionary<Guid, BookingPaymentMark> { [booked.BookingId] = BookingPaymentMark.AwaitingPayment };
        var source = new StudentCommitmentFeedSource(
            new FakeBookingClient { Upcoming = [booked] }, new FakeAttendanceProjectionClient(), Avatars(), PaymentMarks(marks));

        var item = (FeedEventItemDto)Assert.Single(await source.GetAsync(new PlatformActorId(Guid.NewGuid()), Now.AddDays(-7), Now.AddDays(7)));

        Assert.Equal(BookingPaymentMark.AwaitingPayment, item.PaymentMark);
    }

    // #8150 — the owed sum and the pay-by moment travel with the mark to the student's own row; a booking that owes nothing carries neither.
    [Fact]
    public async Task Commitment_AwaitingPayment_CarriesWhatItOwesAndByWhen_AndAPaidOneCarriesNothing()
    {
        var unpaid = Booking("Unpaid Flow", Now.AddDays(1), "Confirmed");
        var paid = Booking("Paid Flow", Now.AddDays(2), "Confirmed");
        var marks = new Dictionary<Guid, BookingPaymentMark>
        {
            [unpaid.BookingId] = BookingPaymentMark.AwaitingPayment,
            [paid.BookingId] = BookingPaymentMark.Paid,
        };
        var payBy = Now.AddHours(20);
        var dues = new Dictionary<Guid, BookingPaymentDue> { [unpaid.BookingId] = new(35_000, payBy) };
        var source = new StudentCommitmentFeedSource(
            new FakeBookingClient { Upcoming = [unpaid, paid] }, new FakeAttendanceProjectionClient(), Avatars(), PaymentMarks(marks, dues));

        var items = (await source.GetAsync(new PlatformActorId(Guid.NewGuid()), Now.AddDays(-7), Now.AddDays(7))).Cast<FeedEventItemDto>().ToList();

        var owing = items.Single(i => i.Title == "Unpaid Flow");
        Assert.Equal(35_000, owing.DueKopecks);
        Assert.Equal(payBy, owing.PayBy);
        var settled = items.Single(i => i.Title == "Paid Flow");
        Assert.Null(settled.DueKopecks);
        Assert.Null(settled.PayBy);
    }

    private static IPersonAvatarClient Avatars(IReadOnlyDictionary<Guid, string>? faces = null)
    {
        var avatars = Substitute.For<IPersonAvatarClient>();
        avatars
            .GetManyAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns(faces ?? new Dictionary<Guid, string>());
        return avatars;
    }

    // #5622 — defaults every booking to None (nothing set here has money or a membership), so the
    // existing fixtures stay unaffected unless a test explicitly wires marks.
    private static IBookingPaymentMarkClient PaymentMarks(IReadOnlyDictionary<Guid, BookingPaymentMark>? marks = null, IReadOnlyDictionary<Guid, BookingPaymentDue>? dues = null)
    {
        var client = Substitute.For<IBookingPaymentMarkClient>();
        client
            .GetManyAsync(Arg.Any<IReadOnlyList<(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId TenantId, Guid BookingId, bool IsFromMembership)>>(), Arg.Any<CancellationToken>())
            .Returns(marks ?? new Dictionary<Guid, BookingPaymentMark>());
        client
            .ReadManyAsync(Arg.Any<IReadOnlyList<(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId TenantId, Guid BookingId, bool IsFromMembership)>>(), Arg.Any<CancellationToken>())
            .Returns(new BookingPaymentRead(marks ?? new Dictionary<Guid, BookingPaymentMark>(), dues ?? new Dictionary<Guid, BookingPaymentDue>()));
        return client;
    }

    private static EnrichedBookingDto BookingWithInstructor(DateTimeOffset start, Guid instructorActorId, string instructorName) => new(
        BookingId: Guid.NewGuid(), TenantId: Guid.NewGuid(), TenantName: "Studio", SlotId: Guid.NewGuid(),
        SlotTitle: "Flow", StartUtc: start, EndUtc: start.AddHours(1), Status: "Confirmed",
        ConfirmedAtUtc: start.AddDays(-3), CancelledAtUtc: null, CancellationReasonCode: null,
        InstructorDisplayName: instructorName, InstructorActorId: instructorActorId);

    private static EnrichedBookingDto BookingIn(Guid tenantId, Guid slotId, string title, DateTimeOffset start) => new(
        BookingId: Guid.NewGuid(), TenantId: tenantId, TenantName: "Studio", SlotId: slotId, SlotTitle: title,
        StartUtc: start, EndUtc: start.AddHours(1), Status: "Confirmed",
        ConfirmedAtUtc: start.AddDays(-3), CancelledAtUtc: null, CancellationReasonCode: null);

    private static EnrichedBookingDto Booking(string title, DateTimeOffset start, string status) => new(
        BookingId: Guid.NewGuid(),
        TenantId: Guid.NewGuid(),
        TenantName: "Studio",
        SlotId: Guid.NewGuid(),
        SlotTitle: title,
        StartUtc: start,
        EndUtc: start.AddHours(1),
        Status: status,
        ConfirmedAtUtc: status == "Confirmed" ? start.AddDays(-3) : null,
        CancelledAtUtc: status == "Cancelled" ? start.AddDays(-3) : null,
        CancellationReasonCode: null);

    // #13667 (board ActualChildBooked): a class booked for a child is one row, naming who is in; the owner's own booking keeps the row.
    [Fact]
    public async Task AChildsClass_IsListedOnce_AndSaysWhetherTheOwnerIsInToo()
    {
        var own = Booking("Together", Now.AddDays(1), "Confirmed");
        var childOnly = Booking("Kids", Now.AddDays(2), "Confirmed");
        var source = new StudentCommitmentFeedSource(new FakeBookingClient
        {
            Upcoming = [own],
            Children =
            [
                new ChildBookingDto(own with { BookingId = Guid.NewGuid() }, "Марко"),
                new ChildBookingDto(childOnly, "Софія"),
                new ChildBookingDto(childOnly with { BookingId = Guid.NewGuid() }, "Марко"),
                new ChildBookingDto(Booking("Far", Now.AddDays(30), "Confirmed"), "Марко"),
            ],
        }, new FakeAttendanceProjectionClient(), Avatars(), PaymentMarks());

        var items = (await source.GetAsync(new PlatformActorId(Guid.NewGuid()), Now.AddDays(-7), Now.AddDays(7))).OrderBy(i => i.FeedTime).ToList();

        Assert.Equal(["Together", "Kids"], items.Select(i => i.Title));
        Assert.Equal((own.BookingId, false), (items[0].BookingId!.Value, items[0].BookedChildOnly));
        Assert.Equal(["Марко"], items[0].BookedChildren!);
        Assert.True(items[1].BookedChildOnly);
        Assert.Equal(["Марко", "Софія"], items[1].BookedChildren!);
    }

    private sealed class FakeBookingClient : IStudentBookingClient
    {
        public IReadOnlyList<EnrichedBookingDto> Upcoming { get; init; } = [];
        public IReadOnlyList<EnrichedBookingDto> History { get; init; } = [];
        public IReadOnlyList<ChildBookingDto> Children { get; init; } = [];

        public Task<IReadOnlyList<ChildBookingDto>> GetChildBookingsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(Children);

        public Task<IReadOnlyList<EnrichedBookingDto>> GetUpcomingBookingsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(Upcoming);

        public Task<IReadOnlyList<EnrichedBookingDto>> GetBookingHistoryAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(History);

        public Task<IReadOnlyList<EnrichedBookingDto>> GetBookingHistoryWithTeacherAsync(
            PlatformActorId studentActorId, PlatformActorId teacherActorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<EnrichedBookingDto>>([]);
    }

    private sealed class FakeAttendanceProjectionClient : ISlotAttendanceProjectionClient
    {
        private readonly Dictionary<Guid, SlotAttendanceOutcome> _sealed = [];

        public void Seal(Guid slotId, params (Guid Actor, PartFulfilment Fulfilment)[] parts)
            => _sealed[slotId] = new SlotAttendanceOutcome(true, parts.ToDictionary(p => p.Actor, p => p.Fulfilment));

        public Task<IReadOnlyDictionary<Guid, SlotAttendanceOutcome>> ForSlotsAsync(
            Guid tenantId, IReadOnlyList<Guid> slotIds, CancellationToken cancellationToken)
        {
            IReadOnlyDictionary<Guid, SlotAttendanceOutcome> map = slotIds.ToDictionary(
                id => id,
                id => _sealed.TryGetValue(id, out var o) ? o : SlotAttendanceOutcome.NotSealed);
            return Task.FromResult(map);
        }
    }
}
