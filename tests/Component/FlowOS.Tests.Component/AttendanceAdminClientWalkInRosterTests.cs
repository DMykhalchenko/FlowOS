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
using FlowOS.Web.Attendance;
using FlowOS.Web.Booking;
using FlowOS.Web.CRM;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;
using AttSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;
using Booking = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using IActOccurrenceRepository = FlowOS.Modules.Attendance.Application.Queries.IActOccurrenceRepository;

namespace FlowOS.Tests.Component;

// #7328 / DEC-211 — the roster shows a person ONCE. A walk-in the conductor admitted is a booking AND a presence part; the
// roster used to render the booking as «no account» and the part as a separate walk-in row. REAL AttendanceAdminClient.
public sealed class AttendanceAdminClientWalkInRosterTests
{
    private static readonly TenantId Tenant = TenantId.New();

    [Fact]
    public async Task ASurrogateWalkInWithABooking_IsOneRow_CarryingTheBooking_AndLeavesTheUnlinkedList()
    {
        var h = new Harness();
        var clientId = h.AddClient(linkedActor: null, "Олена", "Коваль");
        h.AddBooking(clientId);
        h.MarkPresent(TrustSubjectRef.From(Tenant, new ClientId(clientId)));

        var roster = await h.Client.GetRosterForSlotAsync(Tenant.Value, h.SlotId, CancellationToken.None);

        var row = Assert.Single(roster.Rows, r => r.Role == ActRole.Student);
        Assert.Equal(CommitKind.WalkIn, row.CommitKind);
        Assert.Equal(PartFulfilment.Present, row.Fulfilment);
        Assert.Equal(h.BookingId, row.BookingId);
        Assert.NotEqual(Guid.Empty, row.PartId);
        Assert.Empty(roster.UnlinkedStudents);
        Assert.False(row.IsRemovableWalkIn);
    }

    // The control: an unlinked client booked but not yet present is still named in the unlinked list — the merge removes a
    // duplicate, not a person.
    [Fact]
    public async Task AnUnlinkedBookedClientWithNoPresencePart_StaysInTheUnlinkedList()
    {
        var h = new Harness();
        var clientId = h.AddClient(linkedActor: null, "Олена", "Коваль");
        h.AddBooking(clientId);

        var roster = await h.Client.GetRosterForSlotAsync(Tenant.Value, h.SlotId, CancellationToken.None);

        Assert.DoesNotContain(roster.Rows, r => r.Role == ActRole.Student);
        var unlinked = Assert.Single(roster.UnlinkedStudents);
        Assert.Equal(h.BookingId, unlinked.BookingId);
    }

    // A client linked to an account matches their booking by actor already; the row must now also carry the part (the surface
    // keys «Оплата» by it) and the booking (the payment client charges that).
    [Fact]
    public async Task ALinkedWalkInWithABooking_IsOneRow_CarryingBothThePartAndTheBooking()
    {
        var h = new Harness();
        var actor = PlatformActorId.New();
        var clientId = h.AddClient(actor.Value, "Іра", "Мельник");
        h.AddBooking(clientId);
        h.MarkPresent(TrustSubjectRef.From(actor));

        var roster = await h.Client.GetRosterForSlotAsync(Tenant.Value, h.SlotId, CancellationToken.None);

        var row = Assert.Single(roster.Rows, r => r.Role == ActRole.Student);
        Assert.Equal(h.BookingId, row.BookingId);
        Assert.NotEqual(Guid.Empty, row.PartId);
        Assert.Equal(CommitKind.WalkIn, row.CommitKind);
        Assert.False(row.IsRemovableWalkIn);
    }

    // A walk-in from the phone door has a part and no booking: one row, no booking, still removable as before.
    [Fact]
    public async Task ASurrogateWalkInWithNoBooking_IsOneRow_WithNoBooking_AndStaysRemovable()
    {
        var h = new Harness();
        var clientId = h.AddClient(linkedActor: null, "Гість", "Один");
        h.MarkPresent(TrustSubjectRef.From(Tenant, new ClientId(clientId)));

        var roster = await h.Client.GetRosterForSlotAsync(Tenant.Value, h.SlotId, CancellationToken.None);

        var row = Assert.Single(roster.Rows, r => r.Role == ActRole.Student);
        Assert.Null(row.BookingId);
        Assert.True(row.IsRemovableWalkIn);
    }

    // #7480 — a practitioner's class in a rented hall is booked by the student's own actor under the hall's tenant. The roster
    // lists that student as a booked part by the actor, and the studio is given no name: it holds no CRM record of them.
    [Fact]
    public async Task ARentedHallBooking_IsABookedPartByTheActor_WithNoNameAndNoCrmLookup()
    {
        var h = new Harness();
        var student = PlatformActorId.New();
        h.AddRentedBooking(student);

        var roster = await h.Client.GetRosterForSlotAsync(Tenant.Value, h.SlotId, CancellationToken.None);

        var row = Assert.Single(roster.Rows, r => r.Role == ActRole.Student);
        Assert.Equal(student.Value, row.ActorId);
        Assert.Equal(string.Empty, row.DisplayName);
        Assert.Equal(h.BookingId, row.BookingId);
        Assert.Empty(roster.UnlinkedStudents);
        await h.Crm.DidNotReceiveWithAnyArgs().GetClientAsync(default, default, default);
    }

    // #11449 — the booked students came in the order of a random booking id and the walk-ins in the order of the occurrence's parts
    // (a split query with no order), so the roster read in neither the order of a name nor the order of arrival. The host stays first,
    // then every student — booked and walk-in together — by the name read on the row, a nameless one last.
    [Fact]
    public async Task TheStudents_ReadByName_BookedAndWalkInTogether_TheHostFirst_ANamelessOneLast()
    {
        var h = new Harness();
        h.AddBooking(h.AddClient(PlatformActorId.New().Value, "Ярослав", "Мудрий"));
        h.AddRentedBooking(PlatformActorId.New());
        h.AddBooking(h.AddClient(PlatformActorId.New().Value, "Олена", "Яр"));
        var walkIn = h.AddClient(linkedActor: null, "Анна", "Бондар");
        h.MarkPresent(TrustSubjectRef.From(Tenant, new ClientId(walkIn)));
        h.AddBooking(h.AddClient(PlatformActorId.New().Value, "Олена", "Бойко"));

        var roster = await h.Client.GetRosterForSlotAsync(Tenant.Value, h.SlotId, CancellationToken.None);

        Assert.Equal(ActRole.Host, roster.Rows[0].Role);
        Assert.Equal(
            ["Анна Бондар", "Олена Бойко", "Олена Яр", "Ярослав Мудрий", string.Empty],
            roster.Rows.Where(r => r.Role == ActRole.Student).Select(r => r.DisplayName));
    }

    [Fact]
    public async Task TheUnlinkedBookedStudents_ReadByName_NotInBookingOrder()
    {
        var h = new Harness();
        h.AddBooking(h.AddClient(linkedActor: null, "Ярослав", "Мудрий"));
        h.AddBooking(h.AddClient(linkedActor: null, "Анна", "Бондар"));
        h.AddBooking(h.AddClient(linkedActor: null, "Олена", "Яр"));

        var roster = await h.Client.GetRosterForSlotAsync(Tenant.Value, h.SlotId, CancellationToken.None);

        Assert.Equal(["Анна Бондар", "Олена Яр", "Ярослав Мудрий"], roster.UnlinkedStudents.Select(u => u.DisplayName));
    }

    // #8780 / DEC-276 item 4 — the surface hides the client picker and the guest door on a practitioner's class in a hall, so the
    // roster must say which kind of class it is; a studio's own class keeps all three doors.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheRoster_SaysWhetherTheClassIsAPractitionersInAHall(bool practitionersClassInTheHall)
    {
        var h = new Harness(practitionersClassInTheHall);

        var roster = await h.Client.GetRosterForSlotAsync(Tenant.Value, h.SlotId, CancellationToken.None);

        Assert.Equal(practitionersClassInTheHall, roster.PractitionerClassInHall);
    }

    private sealed class Harness
    {
        private readonly ActOccurrence _occurrence;
        private readonly List<BookingDto> _bookings = [];
        private readonly ICrmAdminClient _crm = Substitute.For<ICrmAdminClient>();
        private readonly TrustSubjectRef _host = TrustSubjectRef.From(PlatformActorId.New());

        public ICrmAdminClient Crm => _crm;
        public Guid SlotId { get; }
        public Guid BookingId { get; private set; }
        public AttendanceAdminClient Client { get; }

        public Harness(bool practitionersClassInTheHall = false)
        {
            var start = DateTimeOffset.UtcNow.AddMinutes(-10);
            var slot = ScheduleSlot.CreateHistoricalFixture(
                Tenant, "Вечірня Виньяса", new TimeRange(start, start.AddHours(1)), 10, "Vinyasa", HallId.New(), priceKopecks: 25000,
                ownedBy: practitionersClassInTheHall ? SlotOwner.Practitioner(PlatformActorId.New()) : null);
            SlotId = slot.Id.Value;
            _occurrence = ActOccurrence.OpenOnSchedule(Tenant, new AttSlotId(SlotId), _host, start.AddHours(1));

            var occurrences = Substitute.For<IActOccurrenceRepository>();
            occurrences.FindBySlotAsync(Arg.Any<AttSlotId>(), Tenant, Arg.Any<CancellationToken>()).Returns(_occurrence);
            occurrences.FindAsync(_occurrence.Id, Tenant, Arg.Any<CancellationToken>()).Returns(_occurrence);

            var slots = Substitute.For<IScheduleSlotRepository>();
            slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);
            var instructors = Substitute.For<IStudioInstructorRepository>();
            instructors.GetByIdsAsync(Arg.Any<IReadOnlyList<StudioInstructorId>>(), Arg.Any<CancellationToken>())
                .Returns((IReadOnlyList<StudioInstructor>)[]);

            var services = new ServiceCollection()
                .AddSingleton(occurrences)
                .AddSingleton(slots)
                .AddSingleton(instructors)
                .AddSingleton(Substitute.For<IHallRepository>())
                .AddSingleton(Substitute.For<IStudentClient>())
                .AddSingleton(Substitute.For<FlowOS.Web.Profile.IPersonAvatarClient>())
                .AddSingleton(new ActorSlotBooker(null!, null!, RouteByOwner))
                .AddScoped<GetEventDetailHandler>()
                .AddScoped<FindOccurrenceBySlotQueryHandler>()
                .AddScoped<GetActOccurrenceQueryHandler>()
                .BuildServiceProvider();

            var bookingClient = Substitute.For<IBookingAdminClient>();
            bookingClient.GetSlotBookingsAsync(Tenant, SlotId, Arg.Any<CancellationToken>()).Returns(_ => (IReadOnlyList<BookingDto>)_bookings);

            Client = new AttendanceAdminClient(
                services.GetRequiredService<IServiceScopeFactory>(), bookingClient, _crm, NullLogger<AttendanceAdminClient>.Instance);
        }

        private static FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate RouteByOwner
        {
            get
            {
                var flags = Substitute.For<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>();
                flags.IsEnabled(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.BookingRouteByOwner).Returns(true);
                return flags;
            }
        }

        public Guid AddClient(Guid? linkedActor, string first, string last)
        {
            var id = Guid.NewGuid();
            var dto = new ClientDto(id, first, last, null, null, "Active", true, false, LinkedActorId: linkedActor);
            _crm.GetClientAsync(Tenant, id, Arg.Any<CancellationToken>()).Returns(dto);
            if (linkedActor is { } actor)
                _crm.GetClientByActorAsync(Tenant, actor, Arg.Any<CancellationToken>()).Returns(dto);
            return id;
        }

        public void AddBooking(Guid clientId)
        {
            var booking = Booking.CreateForWalkIn(
                Tenant, new BookingClientId(clientId), new BookingSlotId(SlotId), tenantSuspended: false, bookerIsSlotInstructor: false,
                slotStatusIsBookingOpen: true, DateTimeOffset.UtcNow);
            booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
            BookingId = booking.Id.Value;
            _bookings.Add(BookingDto.From(booking));
        }

        public void AddRentedBooking(PlatformActorId student)
        {
            var booking = Booking.CreateForActorOnTenantSlot(
                student, Tenant, new BookingSlotId(SlotId), slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false,
                slotStatusIsBookingOpen: true, slotStartUtc: new DateTimeOffset(2030, 1, 7, 10, 0, 0, TimeSpan.Zero),
                nowUtc: new DateTimeOffset(2030, 1, 5, 10, 0, 0, TimeSpan.Zero));
            booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
            BookingId = booking.Id.Value;
            _bookings.Add(BookingDto.From(booking));
        }

        public void MarkPresent(TrustSubjectRef student) => _occurrence.RecordStudentPresent(student, _host, CommitKind.WalkIn);
    }
}
