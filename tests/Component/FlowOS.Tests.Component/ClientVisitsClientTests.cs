// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.CRM;
using FlowOS.Web.People;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using AttendanceClientId = FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId;
using AttendanceSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;
using Booking = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #8286 step 4 — what the «Учні» table says about each person's attendance. The reader joins Attendance (who
// was Present as a Student at which slot) with Scheduling (when that slot starts), and decides who a subject IS:
// the platform account a client is linked to, or DEC-057's tenant-local surrogate keyed by their client id.
public sealed class ClientVisitsClientTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 10, 23, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task APersonWithAnAccount_GetsTheirFirstLastAndCount_FromTheStartsOfTheirSlots()
    {
        var actor = PlatformActorId.New();
        var client = Client(linkedActor: actor);
        var first = Slot(Now.AddDays(-60));
        var last = Slot(Now.AddDays(-2));
        var middle = Slot(Now.AddDays(-20));

        var summaries = await Reader([first, middle, last], [Visit(actor, first), Visit(actor, last), Visit(actor, middle)])
            .GetSummariesAsync(Tenant, [client], CancellationToken.None);

        var summary = summaries[client.Id];
        Assert.Equal(first.ScheduledRange.StartUtc, summary.FirstVisitUtc);
        Assert.Equal(last.ScheduledRange.StartUtc, summary.LastVisitUtc);
        Assert.Equal(3, summary.Visits);
    }

    // #7673 (R3c) — a visit to a confidential class is not in the space's visit count or in «last came».
    [Fact]
    public async Task AVisitToAConfidentialClass_IsNotCounted()
    {
        var actor = PlatformActorId.New();
        var client = Client(linkedActor: actor);
        var ordinary = Slot(Now.AddDays(-10));
        var confidential = Slot(Now.AddDays(-2));
        confidential.SetConfidential(true, leaderOwnsTheData: true, hasBookings: false);

        var summaries = await Reader([ordinary, confidential], [Visit(actor, ordinary), Visit(actor, confidential)])
            .GetSummariesAsync(Tenant, [client], CancellationToken.None);

        Assert.Equal(1, summaries[client.Id].Visits);
        Assert.Equal(ordinary.ScheduledRange.StartUtc, summaries[client.Id].LastVisitUtc);
    }

    // DEC-057: a person with no account is recorded under a surrogate keyed by their client id (a walk-in, an anonymous visitor).
    // They have visits like anyone else — the list must not read them as «never came».
    [Fact]
    public async Task APersonWithNoAccount_IsFoundBy_TheirSurrogate()
    {
        var client = Client(linkedActor: null);
        var slot = Slot(Now.AddDays(-3));

        var summaries = await Reader([slot], [VisitOfSurrogate(client, slot)])
            .GetSummariesAsync(Tenant, [client], CancellationToken.None);

        Assert.Equal(1, summaries[client.Id].Visits);
        Assert.Equal(slot.ScheduledRange.StartUtc, summaries[client.Id].LastVisitUtc);
    }

    // A walk-in recorded before the person registered, then booked as an account afterwards: both rows are the same person.
    // The classes are added together, and a class recorded under both subjects is counted once.
    [Fact]
    public async Task ASurrogateVisitAndAnAccountVisit_OfTheSamePerson_AreOnePerson_AndAClassCountsOnce()
    {
        var actor = PlatformActorId.New();
        var client = Client(linkedActor: actor);
        var asWalkIn = Slot(Now.AddDays(-40));
        var asAccount = Slot(Now.AddDays(-5));

        var summaries = await Reader(
                [asWalkIn, asAccount],
                [VisitOfSurrogate(client, asWalkIn), Visit(actor, asAccount), VisitOfSurrogate(client, asAccount)])
            .GetSummariesAsync(Tenant, [client], CancellationToken.None);

        var summary = summaries[client.Id];
        Assert.Equal(2, summary.Visits);
        Assert.Equal(asWalkIn.ScheduledRange.StartUtc, summary.FirstVisitUtc);
        Assert.Equal(asAccount.ScheduledRange.StartUtc, summary.LastVisitUtc);
    }

    [Fact]
    public async Task APersonWhoNeverCame_IsAbsentFromTheResult_NotZero()
    {
        var came = Client(linkedActor: PlatformActorId.New());
        var never = Client(linkedActor: PlatformActorId.New());
        var slot = Slot(Now.AddDays(-3));

        var summaries = await Reader([slot], [Visit(new PlatformActorId(came.LinkedActorId!.Value), slot)])
            .GetSummariesAsync(Tenant, [came, never], CancellationToken.None);

        Assert.True(summaries.ContainsKey(came.Id));
        Assert.False(summaries.ContainsKey(never.Id));
    }

    [Fact]
    public async Task ASomeoneElsesVisit_IsNeverAttributedToThisClient()
    {
        var client = Client(linkedActor: PlatformActorId.New());
        var slot = Slot(Now.AddDays(-3));

        var summaries = await Reader([slot], [Visit(PlatformActorId.New(), slot)])
            .GetSummariesAsync(Tenant, [client], CancellationToken.None);

        Assert.Empty(summaries);
    }

    // A class that was moved is held at its NEW time: the visit is dated by the slot's current start, not by when the
    // booking was made, the part was marked or the class was first scheduled.
    [Fact]
    public async Task AMovedClass_CountsAtItsNewStart()
    {
        var actor = PlatformActorId.New();
        var client = Client(linkedActor: actor);
        // ScheduleSlot.Create compares the start with the REAL clock, so the slot is made far ahead of it and then moved back to the fixed past this test counts at —
        // a start tied to the pinned Now stops being «in the future» the day the real clock passes it (#8943).
        var originalStart = new DateTimeOffset(2099, 6, 1, 10, 0, 0, TimeSpan.Zero);
        var movedStart = Now.AddDays(-7);
        var slot = ScheduleSlot.Create(Tenant, "Хатха", new TimeRange(originalStart, originalStart.AddHours(1)), 10, "Hatha", hallId: null);
        slot.UpdateTimeRange(new TimeRange(movedStart, movedStart.AddHours(1)), nowUtc: Now.AddDays(-20));
        Assert.NotEqual(originalStart, slot.ScheduledRange.StartUtc);

        var summaries = await Reader([slot], [Visit(actor, slot)]).GetSummariesAsync(Tenant, [client], CancellationToken.None);

        Assert.Equal(movedStart, summaries[client.Id].LastVisitUtc);
    }

    // A slot Scheduling cannot resolve (not in this tenant, or a draft with no time) has no start; the visit is not guessed.
    [Fact]
    public async Task AVisitWhoseSlotCannotBeResolved_IsNotCounted()
    {
        var actor = PlatformActorId.New();
        var client = Client(linkedActor: actor);
        var resolvable = Slot(Now.AddDays(-3));
        var unresolvable = Slot(Now.AddDays(-4));

        var summaries = await Reader([resolvable], [Visit(actor, resolvable), Visit(actor, unresolvable)])
            .GetSummariesAsync(Tenant, [client], CancellationToken.None);

        Assert.Equal(1, summaries[client.Id].Visits);
    }

    [Fact]
    public async Task NoClients_AsksNobodyAnything()
    {
        var attendance = Substitute.For<IActOccurrenceRepository>();
        var summaries = await Reader(attendance, Substitute.For<IScheduleSlotRepository>())
            .GetSummariesAsync(Tenant, [], CancellationToken.None);

        Assert.Empty(summaries);
        await attendance.DidNotReceiveWithAnyArgs().ListStudentVisitsInTenantAsync(default, default);
    }

    // The slot lookup is chunked so a studio with years of classes does not send one enormous IN list.
    [Fact]
    public async Task ManySlots_AreLookedUpInChunks()
    {
        var actor = PlatformActorId.New();
        var client = Client(linkedActor: actor);
        var slots = Enumerable.Range(0, 1_200).Select(i => Slot(Now.AddDays(-1 - i))).ToList();
        var slotRepository = SlotRepository(slots);

        var summaries = await Reader(AttendanceOf([.. slots.Select(s => Visit(actor, s))]), slotRepository)
            .GetSummariesAsync(Tenant, [client], CancellationToken.None);

        Assert.Equal(1_200, summaries[client.Id].Visits);
        await slotRepository.Received(3).GetByIdsAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<ScheduleSlotId>>(), Arg.Any<CancellationToken>());
    }

    private static ClientDto Client(PlatformActorId? linkedActor) =>
        new(Guid.NewGuid(), "Анна", "Шевчук", null, null, "Active", GdprConsentGiven: true, IsErased: false,
            LinkedActorId: linkedActor?.Value, RelationshipStartedAt: Now.AddDays(-90));

    private static ScheduleSlot Slot(DateTimeOffset start) =>
        ScheduleSlot.CreateHistoricalFixture(Tenant, "Хатха", new TimeRange(start, start.AddHours(1)), 10, "Hatha", hallId: null);

    private static StudentVisitRef Visit(PlatformActorId actor, ScheduleSlot slot) =>
        new(TrustSubjectRef.From(actor), slot.Id.Value);

    private static StudentVisitRef VisitOfSurrogate(ClientDto client, ScheduleSlot slot) =>
        new(TrustSubjectRef.From(Tenant, new AttendanceClientId(client.Id)), slot.Id.Value);

    private static IClientVisitsClient Reader(IReadOnlyList<ScheduleSlot> resolvable, IReadOnlyList<StudentVisitRef> visits) =>
        Reader(AttendanceOf(visits), SlotRepository(resolvable));

    private static IActOccurrenceRepository AttendanceOf(IReadOnlyList<StudentVisitRef> visits)
    {
        var attendance = Substitute.For<IActOccurrenceRepository>();
        attendance.ListStudentVisitsInTenantAsync(Tenant, Arg.Any<CancellationToken>()).Returns(visits);
        return attendance;
    }

    private static IScheduleSlotRepository SlotRepository(IReadOnlyList<ScheduleSlot> resolvable)
    {
        var slotRepository = Substitute.For<IScheduleSlotRepository>();
        slotRepository.GetByIdsAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<ScheduleSlotId>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var ids = call.Arg<IReadOnlyCollection<ScheduleSlotId>>();
                return (IReadOnlyList<ScheduleSlot>)[.. resolvable.Where(s => ids.Contains(s.Id))];
            });
        return slotRepository;
    }

    private static IClientVisitsClient Reader(IActOccurrenceRepository attendance, IScheduleSlotRepository slots)
    {
        var services = new ServiceCollection();
        services.AddSingleton(attendance);
        services.AddSingleton(slots);
        services.AddScoped<GetStudentVisitsInTenantQueryHandler>();
        services.AddScoped<GetSlotsByIdsQueryHandler>();
        return new ClientVisitsClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }

    // #13873 (board StudentCardVisits) — the list behind «Відвідування ›»: came by either of the two subjects, missed only when marked, cancelled only by the person, newest first, with the hall by its name.
    [Fact]
    public async Task TheList_SaysHowEachClassWent_NewestFirst_AndNothingElse()
    {
        var actor = PlatformActorId.New();
        var client = Client(linkedActor: actor);
        var hall = HallId.New();
        var came = Slot(Now.AddDays(-1), "Came", hall);
        var asWalkIn = Slot(Now.AddDays(-2), "Walk-in");
        var missed = Slot(Now.AddDays(-3), "Missed");
        var cancelled = Slot(Now.AddDays(-5), "Cancelled by the student");
        var bySpace = Slot(Now.AddDays(-7), "Cancelled by the space");
        var unmarked = Slot(Now.AddDays(-9), "Not marked");
        var ahead = Slot(Now.AddDays(4), "Ahead, cancelled");
        var confidential = Slot(Now.AddDays(-4), "Confidential");
        confidential.SetConfidential(true, leaderOwnsTheData: true, hasBookings: false);
        var ofATeacher = ScheduleSlot.CreateHistoricalFixture(Tenant, "A teacher's own in the hall", new TimeRange(Now.AddDays(-6), Now.AddDays(-6).AddHours(1)), 10, "Hatha", hallId: null, ownedBy: SlotOwner.Practitioner(PlatformActorId.New()));

        var occurrence = ActOccurrence.Open(Tenant, new AttendanceSlotId(missed.Id.Value), TrustSubjectRef.From(PlatformActorId.New()), missed.ScheduledRange.EndUtc);
        occurrence.RecordPartNotFulfilled(TrustSubjectRef.From(PlatformActorId.New()), ActRole.Student, TrustSubjectRef.From(actor));

        var attendance = Substitute.For<IActOccurrenceRepository>();
        attendance.ListAttendedSlotIdsBySubjectInTenantAsync(Tenant, TrustSubjectRef.From(actor), Arg.Any<CancellationToken>()).Returns([came.Id.Value, confidential.Id.Value]);
        attendance.ListAttendedSlotIdsBySubjectInTenantAsync(Tenant, TrustSubjectRef.From(Tenant, new AttendanceClientId(client.Id)), Arg.Any<CancellationToken>()).Returns([asWalkIn.Id.Value]);
        attendance.FindBySlotAsync(new AttendanceSlotId(missed.Id.Value), Tenant, Arg.Any<CancellationToken>()).Returns(occurrence);

        var bookings = Substitute.For<IBookingRepository>();
        bookings.FindAllByClientAsync(Tenant, new BookingClientId(client.Id), Arg.Any<CancellationToken>())
            .Returns([Seat(client, came), Seat(client, missed), Seat(client, unmarked), OwnCancel(Seat(client, cancelled), cancelled), OwnCancel(Seat(client, ahead), ahead), SpaceCancel(Seat(client, bySpace), bySpace)]);
        bookings.FindByActorSubjectAsync(actor, Arg.Any<CancellationToken>()).Returns([OwnCancel(ActorSeat(actor, ofATeacher), ofATeacher)]);

        var visits = await ListReader(attendance, bookings, SlotRepository([came, asWalkIn, missed, cancelled, bySpace, unmarked, ahead, confidential, ofATeacher]), new Dictionary<Guid, string> { [hall.Value] = "Bright hall" })
            .GetVisitsAsync(Tenant, client, Now, CancellationToken.None);

        Assert.Equal(
            [("Came", "Bright hall", StudentVisitOutcome.Came), ("Walk-in", null, StudentVisitOutcome.Came), ("Missed", null, StudentVisitOutcome.Missed), ("Cancelled by the student", null, StudentVisitOutcome.Cancelled)],
            visits.Select(v => (v.Title, v.Place, v.Outcome)));
    }

    // A person with no account is read only by the space's own client id.
    [Fact]
    public async Task TheListOfAPersonWithNoAccount_AsksForNoAccount()
    {
        var client = Client(linkedActor: null);
        var attendance = Substitute.For<IActOccurrenceRepository>();
        attendance.ListAttendedSlotIdsBySubjectInTenantAsync(default, default, default).ReturnsForAnyArgs([]);
        var bookings = Substitute.For<IBookingRepository>();
        bookings.FindAllByClientAsync(default, default, default).ReturnsForAnyArgs([]);

        Assert.Empty(await ListReader(attendance, bookings, SlotRepository([]), []).GetVisitsAsync(Tenant, client, Now, CancellationToken.None));

        await attendance.Received(1).ListAttendedSlotIdsBySubjectInTenantAsync(Tenant, TrustSubjectRef.From(Tenant, new AttendanceClientId(client.Id)), Arg.Any<CancellationToken>());
        await bookings.DidNotReceiveWithAnyArgs().FindByActorSubjectAsync(default, default);
    }

    private static ScheduleSlot Slot(DateTimeOffset start, string title, HallId? hall = null) =>
        ScheduleSlot.CreateHistoricalFixture(Tenant, title, new TimeRange(start, start.AddHours(1)), 10, "Hatha", hallId: hall);

    private static Booking Seat(ClientDto client, ScheduleSlot slot)
    {
        var start = slot.ScheduledRange.StartUtc;
        var seat = Booking.Create(Tenant, new BookingClientId(client.Id), new BookingSlotId(slot.Id.Value), false, false, true, start, start.AddDays(-9));
        seat.Confirm(10, false, start.AddDays(-9));
        return seat;
    }

    private static Booking ActorSeat(PlatformActorId actor, ScheduleSlot slot)
    {
        var start = slot.ScheduledRange.StartUtc;
        var seat = Booking.CreateForActorOnTenantSlot(actor, Tenant, new BookingSlotId(slot.Id.Value), true, false, true, start, start.AddDays(-9));
        seat.Confirm(10, false, start.AddDays(-9));
        return seat;
    }

    private static Booking OwnCancel(Booking seat, ScheduleSlot slot)
    {
        seat.Cancel(slot.ScheduledRange.StartUtc.AddDays(-5), slot.ScheduledRange.StartUtc, TimeSpan.FromHours(2), "student_cancelled");
        return seat;
    }

    private static Booking SpaceCancel(Booking seat, ScheduleSlot slot)
    {
        seat.CancelBySpace(slot.ScheduledRange.StartUtc.AddDays(-1), slot.ScheduledRange.StartUtc);
        return seat;
    }

    private static IClientVisitsClient ListReader(IActOccurrenceRepository attendance, IBookingRepository bookings, IScheduleSlotRepository slots, Dictionary<Guid, string> hallNames)
    {
        var halls = Substitute.For<IHallNameLookup>();
        halls.GetNamesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(hallNames);
        var services = new ServiceCollection()
            .AddSingleton(attendance).AddSingleton(bookings).AddSingleton(slots).AddSingleton(halls)
            .AddScoped<GetAttendedSlotIdsBySubjectInTenantQueryHandler>().AddScoped<GetSlotsByIdsQueryHandler>();
        return new ClientVisitsClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }
}
