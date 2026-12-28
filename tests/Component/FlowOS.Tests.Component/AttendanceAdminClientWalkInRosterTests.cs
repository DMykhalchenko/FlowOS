// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Booking;
using FlowOS.Web.CRM;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Identity;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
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

    // #13667, DEC-451 — a child on the family's membership has no account and is still a row the conductor can mark: the row's id is the client card, not an «no account» line.
    [Fact]
    public async Task ABookedChildOfAFamilyMembership_IsAMarkableRow()
    {
        var h = new Harness();
        var clientId = h.AddClient(linkedActor: null, "Марко", "Коваль");
        h.AddChildBooking(clientId);

        var roster = await h.Client.GetRosterForSlotAsync(Tenant.Value, h.SlotId, CancellationToken.None);

        var row = Assert.Single(roster.Rows, r => r.Role == ActRole.Student);
        Assert.Equal(clientId, row.ActorId);
        Assert.Equal(PartFulfilment.Pending, row.Fulfilment);
        Assert.Empty(roster.UnlinkedStudents);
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

    // D52-X59/X59a (board AttendNamesakes) — in «Хто прийшов» two students with one name carry the phone tail by the VIEWER's rule (HostPhoneRule, the client card's): the space's
    // host sees the tail of the record that has a phone and «номер приховано» for the other; a name nobody repeats is unmarked and its phone is never read.
    [Fact]
    public async Task TheHost_SeesTheTailOfTheNamesakeWithAPhone_HiddenForTheOther_AndNoMarkOnAUniqueName()
    {
        var h = new Harness();
        var withPhone = PlatformActorId.New();
        var withoutPhone = PlatformActorId.New();
        var anna = PlatformActorId.New();
        h.AddBooking(h.AddClient(withPhone.Value, "Марія", "Коваль", "+380671234567"));
        h.AddBooking(h.AddClient(withoutPhone.Value, "Марія", "Коваль"));
        h.AddBooking(h.AddClient(anna.Value, "Анна", "Бондар", "+380501112233"));

        var roster = await h.Client.GetRosterForSlotAsync(Tenant.Value, h.SlotId, CancellationToken.None, h.HostViewer.Value);

        Assert.Equal("•• 45 67", Student(roster, withPhone).Namesake!.PhoneTail);
        Assert.Null(Assert.IsType<NamesakeMark>(Student(roster, withoutPhone).Namesake).PhoneTail);
        Assert.Null(Student(roster, anna).Namesake);
        await h.Crm.DidNotReceive().GetClientByActorAsync(Tenant, anna.Value, Arg.Any<CancellationToken>());
    }

    // A read that draws no names (the payment step asks for the roster with no viewer) marks nothing and asks nobody's phone rule.
    [Fact]
    public async Task WithNoViewer_NoRowIsMarked_AndNoPhoneRuleIsAsked()
    {
        var h = new Harness();
        h.AddBooking(h.AddClient(PlatformActorId.New().Value, "Марія", "Коваль", "+380671234567"));
        h.AddBooking(h.AddClient(PlatformActorId.New().Value, "Марія", "Коваль"));

        var roster = await h.Client.GetRosterForSlotAsync(Tenant.Value, h.SlotId, CancellationToken.None);

        Assert.All(roster.Rows, r => Assert.Null(r.Namesake));
        await h.Authority.DidNotReceiveWithAnyArgs().IsOwnerOrAdminAsync(default, default, default);
    }

    // DEC-057's surrogate walk-in: its subject IS the CRM client, so its phone is read from that record (the host sees the tail) and the id is never passed on as a person's;
    // a viewer who is not the space's host or admin sees no digit of a record the space keeps.
    [Theory]
    [InlineData(true, "•• 45 67")]
    [InlineData(false, null)]
    public async Task ASurrogateWalkInNamesake_IsReadThroughItsOwnRecord_AndShowsItsTailOnlyToTheSpace(bool viewerIsHost, string? expected)
    {
        var h = new Harness();
        var booked = PlatformActorId.New();
        h.AddBooking(h.AddClient(booked.Value, "Марія", "Коваль"));
        var walkIn = h.AddClient(linkedActor: null, "Марія", " Коваль ", "+380671234567");
        h.MarkPresent(TrustSubjectRef.From(Tenant, new ClientId(walkIn)));

        var roster = await h.Client.GetRosterForSlotAsync(Tenant.Value, h.SlotId, CancellationToken.None, viewerIsHost ? h.HostViewer.Value : Guid.NewGuid());

        Assert.Equal(expected, Assert.IsType<NamesakeMark>(Student(roster, new PlatformActorId(walkIn)).Namesake).PhoneTail);
        Assert.Null(Assert.IsType<NamesakeMark>(Student(roster, booked).Namesake).PhoneTail);
        await h.Crm.DidNotReceive().GetClientByActorAsync(Tenant, walkIn, Arg.Any<CancellationToken>());
    }

    private static RosterRowDto Student(RosterDto roster, PlatformActorId subject) =>
        Assert.Single(roster.Rows, r => r.Role == ActRole.Student && r.ActorId == subject.Value);

    private sealed class Harness
    {
        private readonly ActOccurrence _occurrence;
        private readonly List<BookingDto> _bookings = [];
        private readonly ICrmAdminClient _crm = Substitute.For<ICrmAdminClient>();
        private readonly TrustSubjectRef _host = TrustSubjectRef.From(PlatformActorId.New());
        private readonly ISpaceAuthority _authority = Substitute.For<ISpaceAuthority>();

        private readonly IMembershipRepository _memberships = Substitute.For<IMembershipRepository>();

        public ICrmAdminClient Crm => _crm;
        public ISpaceAuthority Authority => _authority;
        // The space's owner looking at «Хто прийшов»; any other id is a viewer the space's rule does not cover (a teacher with no edge to anyone here).
        public PlatformActorId HostViewer { get; } = PlatformActorId.New();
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
                .AddSingleton(_memberships)
                .AddSingleton(instructors)
                .AddSingleton(Substitute.For<IHallRepository>())
                .AddSingleton(Substitute.For<IStudentClient>())
                .AddSingleton(Substitute.For<FlowOS.Web.Profile.IPersonAvatarClient>())
                .AddSingleton(new ActorSlotBooker(null!, null!, RouteByOwner))
                .AddScoped<GetEventDetailHandler>()
                .AddScoped<FindOccurrenceBySlotQueryHandler>()
                .AddScoped<GetActOccurrenceQueryHandler>()
                .AddSingleton(_authority)
                .AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OffReleaseFlagGate())
                .AddSingleton(Substitute.For<FlowOS.Modules.Relationships.Application.Queries.IEdgeRepository>())
                .AddSingleton(Substitute.For<FlowOS.Modules.Relationships.Application.Queries.IStudentProfileRepository>())
                .AddSingleton(Substitute.For<UserManager<FlowOSUser>>(Substitute.For<IUserStore<FlowOSUser>>(), null, null, null, null, null, null, null, null))
                .AddScoped<GetStudentContactForTeacherHandler>()
                .AddScoped<GetStudentContactForSpaceHandler>()
                .BuildServiceProvider();
            _authority.IsOwnerOrAdminAsync(Arg.Any<PlatformActorId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(call => call.ArgAt<PlatformActorId>(0) == HostViewer && call.ArgAt<TenantId>(1) == Tenant);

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

        public Guid AddClient(Guid? linkedActor, string first, string last, string? phone = null)
        {
            var id = Guid.NewGuid();
            var dto = new ClientDto(id, first, last, null, phone, "Active", true, false, LinkedActorId: linkedActor);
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

        public void AddChildBooking(Guid clientId)
        {
            var from = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
            var membership = Membership.Create(Tenant, MembershipClientId.New(), "Family", 8, from, from.AddYears(1), purchasedAt: from, seats: 3, allowsChildren: true);
            membership.AddMember(new MembershipClientId(clientId), isChild: true, from);
            _memberships.FindAsync(membership.Id, Tenant, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Membership?>(membership));

            var booking = Booking.CreateForWalkIn(
                Tenant, new BookingClientId(clientId), new BookingSlotId(SlotId), tenantSuspended: false, bookerIsSlotInstructor: false,
                slotStatusIsBookingOpen: true, from.AddDays(11), membershipId: membership.Id.Value);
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
