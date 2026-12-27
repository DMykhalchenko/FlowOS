using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.People;
using FlowOS.Web.Security;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Booking = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #13592 — what «Відвідування» of one student reads: attended from the teacher's acts, missed from the mark, cancelled only when the student cancelled.
public sealed class TeacherStudentVisitsReadTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly PlatformActorId _student = PlatformActorId.New();

    private ScheduleSlot Slot(int daysAgo, string title)
    {
        var start = Now.AddDays(-daysAgo);
        var slot = ScheduleSlot.CreateHistoricalFixture(null, title, new TimeRange(start, start.AddHours(1)), 10, "yoga", null, ownedBy: SlotOwner.Practitioner(_teacher), location: "Studio");
        slot.OpenBooking(silent: true, nowUtc: start.AddDays(-7));
        return slot;
    }

    private Booking Seat(ScheduleSlot slot)
    {
        var booking = Booking.CreateForVenuelessEvent(_student, new BookingSlotId(slot.Id.Value), false, true, slot.ScheduledRange.StartUtc, slot.ScheduledRange.StartUtc.AddDays(-3));
        booking.Confirm(10, false, slot.ScheduledRange.StartUtc.AddDays(-3));
        return booking;
    }

    [Fact]
    public async Task ListsCameMissedAndOwnCancellations_NewestFirst_AndNothingElse()
    {
        var came = Slot(1, "Came");
        var missed = Slot(3, "Missed");
        var cancelled = Slot(5, "Cancelled by the student");
        var bySpace = Slot(7, "Cancelled by the space");
        var unmarked = Slot(9, "Not marked yet");

        var missedOccurrence = ActOccurrence.Open(null, new SlotId(missed.Id.Value), TrustSubjectRef.From(_teacher), missed.ScheduledRange.EndUtc);
        missedOccurrence.RecordPartNotFulfilled(TrustSubjectRef.From(_teacher), ActRole.Student, TrustSubjectRef.From(_student));

        var own = Seat(cancelled);
        own.Cancel(cancelled.ScheduledRange.StartUtc.AddDays(-1), cancelled.ScheduledRange.StartUtc, TimeSpan.FromHours(2), "student_cancelled");
        var space = Seat(bySpace);
        space.CancelBySpace(bySpace.ScheduledRange.StartUtc.AddDays(-1), bySpace.ScheduledRange.StartUtc);

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetOwnedOrLedInWindowAsync(_teacher, Arg.Any<IReadOnlyList<StudioInstructorId>>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ScheduleSlot>>([came, missed, cancelled, bySpace, unmarked]));
        var instructors = Substitute.For<IStudioInstructorRepository>();
        instructors.GetByLinkedActorIdsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<StudioInstructor>>([]));
        var actRef = Guid.NewGuid();
        var acts = Substitute.For<ITeacherClientRepository>();
        acts.ListActOccurrencesAsync(_teacher, _student, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Guid>>([actRef]));
        var occurrences = Substitute.For<IActOccurrenceRepository>();
        occurrences.FindSlotsOfAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<Guid, Guid>>(new Dictionary<Guid, Guid> { [actRef] = came.Id.Value }));
        occurrences.FindBySlotAsync(new SlotId(missed.Id.Value), Arg.Any<FlowOS.BuildingBlocks.Domain.Tenancy.TenantId?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ActOccurrence?>(missedOccurrence));
        var clients = Substitute.For<IClientRepository>();
        clients.GetByLinkedActorAcrossTenantsAsync(_student, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Client>>([]));
        var bookings = Substitute.For<IBookingRepository>();
        bookings.GetBySlotIdsAsync(Arg.Any<IReadOnlyCollection<BookingSlotId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<Booking>>([Seat(came), Seat(missed), own, space, Seat(unmarked)]));

        var services = new ServiceCollection()
            .AddSingleton(slots).AddSingleton(instructors).AddSingleton(acts).AddSingleton(occurrences).AddSingleton(clients).AddSingleton(bookings)
            .BuildServiceProvider();

        var visits = await new PeopleClient(services.GetRequiredService<IServiceScopeFactory>(), Substitute.For<ISpaceStaffGuard>())
            .GetTeacherStudentVisitsAsync(_teacher, _student, Now, CancellationToken.None);

        Assert.Equal(
            [("Came", StudentVisitOutcome.Came), ("Missed", StudentVisitOutcome.Missed), ("Cancelled by the student", StudentVisitOutcome.Cancelled)],
            visits.Select(v => (v.Title, v.Outcome)));
    }
}
