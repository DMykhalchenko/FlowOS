// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Booking;
using FlowOS.Web.CRM;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;
using AttSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;
using Booking = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using BookingStatus = FlowOS.Modules.Booking.Domain.Entities.BookingStatus;
using IActOccurrenceRepository = FlowOS.Modules.Attendance.Application.Queries.IActOccurrenceRepository;
using IBookingRepository = FlowOS.Modules.Booking.Application.Queries.IBookingRepository;

namespace FlowOS.Tests.Component;

// #7328 / DEC-211 — «Прийшла без запису»: one action, four modules, no shared transaction. Every case is asserted by what was
// WRITTEN and what was not — the booking stored, the part laid, the CRM client made, the payment asked for — not by a status word.
public sealed class WalkInAdmissionClientTests
{
    [Fact]
    public async Task ANewPerson_GetsAConfirmedWalkInBooking_AndAWalkInPresentMark()
    {
        var h = new Harness();

        var result = await h.Client.AdmitAsync(h.Admit(first: " Олена ", last: "Коваль "), h.Conductor, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var booking = Assert.Single(h.StoredBookings);
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
        Assert.Equal(FlowOS.Modules.Booking.Domain.ValueObjects.BookingSource.WalkIn, booking.Source);
        Assert.Equal(booking.Id.Value, result.BookingId);
        var part = Assert.Single(h.Occurrence.Parts, p => p.Role == ActRole.Student);
        Assert.Equal(CommitKind.WalkIn, part.CommitKind);
        Assert.Equal(PartFulfilment.Present, part.Fulfilment);
        Assert.Equal(part.Id.Value, result.WalkInPartId);
        await h.Crm.Received(1).CreateClientAsync(h.Tenant, Arg.Is<string>(f => f == "Олена"), Arg.Is<string>(l => l == "Коваль"), Arg.Is<string?>(e => e == null), Arg.Is<string?>(p => p == null), Arg.Any<CancellationToken>());
        Assert.Null(result.Payment);
        await h.Payments.DidNotReceiveWithAnyArgs().RequestAsync(default, default, default, default);
    }

    // #14053 (DEC-458) — the class is a teacher's, and the one admitting is a Host of the studio.
    [Fact]
    public async Task AStudioHost_AdmitsAPerson_ToATeachersClass()
    {
        var h = new Harness(hostOfATeachersClass: true);

        var result = await h.Client.AdmitAsync(h.Admit(first: "Олена", last: "Коваль"), h.Conductor, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(h.Occurrence.Parts, p => p.Role == ActRole.Student);
    }

    [Fact]
    public async Task AnExistingClientOfTheStudio_IsAdmittedWithoutCreatingAnotherOne()
    {
        var h = new Harness();
        var existing = h.KnownClient("Іра", "Мельник");

        var result = await h.Client.AdmitAsync(h.Admit(clientId: existing.Id), h.Conductor, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(existing.Id, result.ClientId);
        await h.Crm.DidNotReceiveWithAnyArgs().CreateClientAsync(default, default!, default!, default, default, default);
        Assert.Single(h.StoredBookings);
    }

    [Fact]
    public async Task AFullClass_IsRefusedWithTheTypedError_AndNothingIsWritten()
    {
        var h = new Harness(capacity: 2, alreadyBooked: 2);

        var result = await h.Client.AdmitAsync(h.Admit(first: "Олена", last: "Коваль"), h.Conductor, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal("booking.class_is_full", result.ErrorCode);
        h.AssertNothingWritten();
    }

    // The authoritative check is the aggregate's, under the slot lock: availability read a free seat, a rival took it first.
    [Fact]
    public async Task ASeatTakenInTheMeantime_IsRefusedByTheAggregate_AndNoPresenceIsMarked()
    {
        var h = new Harness(capacity: 2, alreadyBooked: 1, countUnderLock: 2);

        var result = await h.Client.AdmitAsync(h.Admit(first: "Олена", last: "Коваль"), h.Conductor, CancellationToken.None);

        Assert.Equal("booking.class_is_full", result.ErrorCode);
        Assert.Empty(h.StoredBookings);
        Assert.DoesNotContain(h.Occurrence.Parts, p => p.Role == ActRole.Student);
    }

    [Fact]
    public async Task APresenceMarkTheAggregateRefuses_WithdrawsTheBookingJustMade()
    {
        var h = new Harness();
        // The class's own host cannot also be one of its students: the booking goes through, the presence mark is refused.
        var host = h.KnownClient("Господар", "Класу", linkedActor: h.Conductor.Value);

        var result = await h.Client.AdmitAsync(h.Admit(clientId: host.Id), h.Conductor, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal("act.subject_already_holds_role", result.ErrorCode);
        var booking = Assert.Single(h.StoredBookings);
        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.Equal(FlowOS.Modules.Booking.Domain.Entities.BookingCancellationReasons.WalkInAdmissionFailed, booking.CancellationReasonCode);
        Assert.DoesNotContain(h.Occurrence.Parts, p => p.Role == ActRole.Student);
        await h.Payments.DidNotReceiveWithAnyArgs().RequestAsync(default, default, default, default);
    }

    [Fact]
    public async Task WhenTheWithdrawalItselfFails_TheOperatorIsToldSo_NotGivenTheCauseAlone()
    {
        var h = new Harness(bookingsCannotBeFoundAgain: true);
        var host = h.KnownClient("Господар", "Класу", linkedActor: h.Conductor.Value);

        var result = await h.Client.AdmitAsync(h.Admit(clientId: host.Id), h.Conductor, CancellationToken.None);

        Assert.Equal(WalkInAdmissionClient.RollbackFailed, result.ErrorCode);
        Assert.Equal(BookingStatus.Confirmed, Assert.Single(h.StoredBookings).Status);
    }

    [Fact]
    public async Task OnTheSpotCash_IsTakenOnTheBookingsOrder_AfterBothWrites()
    {
        var h = new Harness();

        var result = await h.Client.AdmitAsync(h.Admit(first: "Олена", last: "Коваль", cash: 25000), h.Conductor, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var bookingId = Assert.Single(h.StoredBookings).Id.Value;
        Received.InOrder(() =>
        {
            h.Payments.RequestAsync(h.SlotId, ClassPaymentSubject.Booking(bookingId), h.Conductor, Arg.Any<CancellationToken>());
            h.Payments.RecordCashAsync(h.SlotId, ClassPaymentSubject.Booking(bookingId), h.Conductor, 25000, Arg.Any<CancellationToken>());
        });
        await h.Payments.DidNotReceive().RequestAsync(h.SlotId, Arg.Is<ClassPaymentSubject>(s => s.Kind == ClassPaymentSubjectKind.WalkIn), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>());
        Assert.Equal(WalkInPaymentKind.Settled, result.Payment!.Kind);
    }

    [Fact]
    public async Task ARefusedPayment_DoesNotUndoTheAdmission_ThePersonIsInTheRoom()
    {
        var h = new Harness(cashRefusedWith: "payment.amount_exceeds_outstanding");

        var result = await h.Client.AdmitAsync(h.Admit(first: "Олена", last: "Коваль", cash: 99999), h.Conductor, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("payment.amount_exceeds_outstanding", result.Payment!.ErrorCode);
        Assert.Equal(BookingStatus.Confirmed, Assert.Single(h.StoredBookings).Status);
        Assert.Single(h.Occurrence.Parts, p => p.Role == ActRole.Student);
    }

    // Review of #7908: a throw in the cash step must not turn a written admission into a failed call.
    [Fact]
    public async Task ACashStepThatThrows_IsAReportedPaymentFailure_NotAFailedAdmission()
    {
        var h = new Harness(cashThrows: true);

        var result = await h.Client.AdmitAsync(h.Admit(first: "Олена", last: "Коваль", cash: 25000), h.Conductor, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(WalkInAdmissionClient.PaymentFailed, result.Payment!.ErrorCode);
        Assert.Equal(BookingStatus.Confirmed, Assert.Single(h.StoredBookings).Status);
        Assert.Single(h.Occurrence.Parts, p => p.Role == ActRole.Student);
    }

    [Fact]
    public async Task SomeoneWhoDoesNotConduct_IsRefused_AndNothingIsWritten()
    {
        var h = new Harness(mayConduct: false);

        var result = await h.Client.AdmitAsync(h.Admit(first: "Олена", last: "Коваль"), PlatformActorId.New(), CancellationToken.None);

        Assert.Equal("act.not_conductor", result.ErrorCode);
        h.AssertNothingWritten();
    }

    // Tenant isolation: a client id from another studio is looked up in THIS tenant and not found; no booking is made for it.
    [Fact]
    public async Task AClientOfAnotherStudio_IsNotFound_AndNoBookingIsMadeForIt()
    {
        var h = new Harness();
        var foreign = Guid.NewGuid();

        var result = await h.Client.AdmitAsync(h.Admit(clientId: foreign), h.Conductor, CancellationToken.None);

        Assert.Equal(WalkInAdmissionClient.ClientNotFound, result.ErrorCode);
        await h.Crm.Received().GetClientAsync(h.Tenant, foreign, Arg.Any<CancellationToken>());
        await h.Crm.DidNotReceive().GetClientAsync(Arg.Is<TenantId>(t => t != h.Tenant), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        h.AssertNothingWritten();
    }

    [Fact]
    public async Task AClassNobodyHasOpenedForMarking_IsRefused_AndNothingIsWritten()
    {
        var h = new Harness(occurrenceOpened: false);

        var result = await h.Client.AdmitAsync(h.Admit(first: "Олена", last: "Коваль"), h.Conductor, CancellationToken.None);

        Assert.Equal(WalkInAdmissionClient.NotOpen, result.ErrorCode);
        h.AssertNothingWritten();
    }

    [Theory]
    [InlineData(null, "Коваль")]
    [InlineData("Олена", " ")]
    public async Task ANewPersonWithNoFullName_IsRefused_BeforeAnythingIsWritten(string? first, string? last)
    {
        var h = new Harness();

        var result = await h.Client.AdmitAsync(h.Admit(first: first, last: last), h.Conductor, CancellationToken.None);

        Assert.Equal(WalkInAdmissionClient.NameRequired, result.ErrorCode);
        h.AssertNothingWritten();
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

    // #7480 / DEC-276 item 4, DEC-281 — a practitioner's class in the hall takes a person with an account and a code only; a picked
    // client or a typed name is refused before the CRM, the booking or the presence mark is touched.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APractitionersClassInTheHall_RefusesAPickedClientAndATypedName_AndWritesNothing(bool picked)
    {
        var h = new Harness(practitionersClassInTheHall: true);
        var admission = picked ? h.Admit(clientId: h.KnownClient("Іра", "Мельник").Id) : h.Admit(first: "Олена", last: "Коваль");

        var result = await h.Client.AdmitAsync(admission, h.Conductor, CancellationToken.None);

        Assert.Equal(WalkInAdmissionClient.AccountRequired, result.ErrorCode);
        h.AssertNothingWritten();
    }

    private sealed class Harness
    {
        private readonly List<Booking> _stored = [];

        public TenantId Tenant { get; } = TenantId.New();
        public Guid SlotId { get; }
        public PlatformActorId Conductor { get; } = PlatformActorId.New();
        public ActOccurrence Occurrence { get; }
        public ICrmAdminClient Crm { get; } = Substitute.For<ICrmAdminClient>();
        public IWalkInPaymentClient Payments { get; } = Substitute.For<IWalkInPaymentClient>();
        public IReadOnlyList<Booking> StoredBookings => _stored;
        public WalkInAdmissionClient Client { get; }

        public Harness(
            int capacity = 10, int alreadyBooked = 0, int? countUnderLock = null, bool mayConduct = true, bool occurrenceOpened = true,
            bool bookingsCannotBeFoundAgain = false, string? cashRefusedWith = null, bool cashThrows = false,
            bool practitionersClassInTheHall = false, bool hostOfATeachersClass = false)
        {
            var start = DateTimeOffset.UtcNow.AddMinutes(-10);
            var slot = ScheduleSlot.CreateHistoricalFixture(
                Tenant, "Вечірня Виньяса", new TimeRange(start, start.AddHours(1)), capacity, "Vinyasa", HallId.New(), priceKopecks: 25000,
                ownedBy: practitionersClassInTheHall ? SlotOwner.Practitioner(PlatformActorId.New()) : null);
            slot.OpenBooking();
            SlotId = slot.Id.Value;

            Occurrence = ActOccurrence.OpenOnSchedule(
                Tenant, new AttSlotId(SlotId), TrustSubjectRef.From(Conductor), start.AddHours(1),
                conductor: hostOfATeachersClass ? TrustSubjectRef.From(PlatformActorId.New()) : null);
            var hosts = Substitute.For<ITenantHostResolver>();
            hosts.IsHostOfTenantAsync(Tenant, Conductor, Arg.Any<CancellationToken>()).Returns(hostOfATeachersClass);

            var occurrences = Substitute.For<IActOccurrenceRepository>();
            if (occurrenceOpened)
            {
                occurrences.FindBySlotAsync(Arg.Any<AttSlotId>(), Tenant, Arg.Any<CancellationToken>()).Returns(Occurrence);
                occurrences.FindAsync(Occurrence.Id, Tenant, Arg.Any<CancellationToken>()).Returns(Occurrence);
            }

            var slots = Substitute.For<IScheduleSlotRepository>();
            slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);
            slots.FindAsync(slot.Id, Tenant, Arg.Any<CancellationToken>()).Returns(slot);
            var instructors = Substitute.For<IStudioInstructorRepository>();
            instructors.GetByIdsAsync(Arg.Any<IReadOnlyList<StudioInstructorId>>(), Arg.Any<CancellationToken>())
                .Returns((IReadOnlyList<StudioInstructor>)[]);

            var bookings = Substitute.For<IBookingRepository>();
            bookings.HasActiveBookingForSlotAsync(Tenant, Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.ClientId>(), Arg.Any<BookingSlotId>(), Arg.Any<CancellationToken>())
                .Returns(false);
            bookings.CountConfirmedForSlotAsync(Tenant, Arg.Any<BookingSlotId>(), Arg.Any<CancellationToken>()).Returns(countUnderLock ?? alreadyBooked);
            bookings.ExecuteUnderSlotCapacityLockAsync(
                    Arg.Any<BookingSlotId>(), Arg.Any<Func<CancellationToken, Task<BookingDto>>>(), Arg.Any<CancellationToken>())
                .Returns(ci => ci.Arg<Func<CancellationToken, Task<BookingDto>>>()(ci.Arg<CancellationToken>()));
            bookings.AddAsync(Arg.Do<Booking>(_stored.Add), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
            bookings.FindAsync(Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.BookingId>(), Tenant, Arg.Any<CancellationToken>())
                .Returns(ci => bookingsCannotBeFoundAgain ? null : _stored.FirstOrDefault(b => b.Id == ci.Arg<FlowOS.Modules.Booking.Domain.ValueObjects.BookingId>()));

            var attendance = Substitute.For<IAttendanceAdminClient>();
            attendance.MayConductAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
                .Returns(ci => mayConduct && ci.ArgAt<Guid>(0) == Tenant.Value && ci.ArgAt<Guid>(1) == SlotId && ci.ArgAt<Guid>(2) == Conductor.Value);

            var bookingClient = Substitute.For<IBookingAdminClient>();
            bookingClient.GetSlotAvailabilityAsync(Tenant, SlotId, Arg.Any<CancellationToken>())
                .Returns(new ClassAvailabilityDto(SlotId, start, start.AddHours(1), capacity, alreadyBooked, true, true));

            Payments.RequestAsync(SlotId, Arg.Any<ClassPaymentSubject>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
                .Returns(new WalkInPaymentState(WalkInPaymentKind.Payable, OutstandingKopecks: 25000));
            Payments.RecordCashAsync(SlotId, Arg.Any<ClassPaymentSubject>(), Arg.Any<PlatformActorId>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
                .Returns(cashRefusedWith is null ? new WalkInPaymentState(WalkInPaymentKind.Settled) : WalkInPaymentState.Refused(cashRefusedWith));

            if (cashThrows)
                Payments.RecordCashAsync(SlotId, Arg.Any<ClassPaymentSubject>(), Arg.Any<PlatformActorId>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
                    .Returns<WalkInPaymentState>(_ => throw new InvalidOperationException("boom"));

            Crm.CreateClientAsync(Tenant, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
                .Returns(ci => new ClientDto(Guid.NewGuid(), ci.ArgAt<string>(1), ci.ArgAt<string>(2), null, null, "Active", true, false));

            var membershipRepository = Substitute.For<FlowOS.Modules.Memberships.Application.Queries.IMembershipRepository>();
            membershipRepository.GetByClientAsync(
                    Arg.Any<TenantId>(), Arg.Any<FlowOS.Modules.Memberships.Domain.ValueObjects.MembershipClientId>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
                .Returns(Array.Empty<FlowOS.Modules.Memberships.Domain.Aggregates.Membership>());

            var services = new ServiceCollection()
                .AddSingleton(occurrences)
                .AddSingleton(slots)
                .AddSingleton(instructors)
                .AddSingleton(Substitute.For<IHallRepository>())
                .AddSingleton(bookings)
                .AddSingleton(hosts)
                .AddSingleton(new ActorSlotBooker(null!, null!, RouteByOwner))
                .AddScoped<GetEventDetailHandler>()
                .AddScoped<FindOccurrenceBySlotQueryHandler>()
                .AddScoped<GetActOccurrenceQueryHandler>()
                .AddScoped<RecordStudentPresentHandler>()
                .AddScoped<CreateWalkInBookingHandler>()
                .AddScoped<CancelWalkInBookingHandler>()
                .AddSingleton(new SlotStartLookup(new GetSlotsByIdsQueryHandler(slots), slots))
                .AddSingleton(new SlotInstructorBookerCheck(
                    new GetClientsByIdsQueryHandler(Substitute.For<IClientRepository>()), new IsActorSlotInstructorHandler(slots, instructors)))
                .AddSingleton(new UsableMembershipLookup(
                    new FlowOS.Modules.Memberships.Application.Queries.GetUsableMembershipQueryHandler(
                        new FlowOS.Modules.Memberships.Application.Queries.GetUsableMembershipsQueryHandler(membershipRepository)),
                    new FlowOS.Web.Scheduling.StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build()),
                    FixedSlotFormat.Group))
                .BuildServiceProvider();

            Client = new WalkInAdmissionClient(
                services.GetRequiredService<IServiceScopeFactory>(), attendance, bookingClient, Crm, Payments, NullLogger<WalkInAdmissionClient>.Instance);
        }

        public WalkInAdmission Admit(Guid? clientId = null, string? first = null, string? last = null, long? cash = null) =>
            new(SlotId, clientId, first, last, cash);

        public ClientDto KnownClient(string first, string last, Guid? linkedActor = null)
        {
            var dto = new ClientDto(Guid.NewGuid(), first, last, null, null, "Active", true, false, LinkedActorId: linkedActor);
            Crm.GetClientAsync(Tenant, dto.Id, Arg.Any<CancellationToken>()).Returns(dto);
            return dto;
        }

        public void AssertNothingWritten()
        {
            Assert.Empty(_stored);
            Assert.DoesNotContain(Occurrence.Parts, p => p.Role == ActRole.Student);
            Crm.DidNotReceiveWithAnyArgs().CreateClientAsync(default, default!, default!, default, default, default);
            Payments.DidNotReceiveWithAnyArgs().RequestAsync(default, default, default, default);
        }
    }
}
