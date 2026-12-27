// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Payments;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Booking;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using AttendanceClientId = FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId;
using MembershipClientId = FlowOS.Modules.Memberships.Domain.ValueObjects.MembershipClientId;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;
using BookedThrough = FlowOS.Modules.Booking.Domain.ValueObjects.BookedThrough;

namespace FlowOS.Tests.Component;

// #7674 — the roster is composed in Web, and WHICH fields exist depends on who asks. The cases that matter are
// the ones where a role must get less: the host who does not lead reads no notes, a stranger reads nothing, and
// the module is not even asked.
public sealed class ClassRosterClientTests
{
    private static readonly TenantId Studio = TenantId.New();
    // The moment the run starts, not a date. The slots below are built with the real ScheduleSlot.Create, which refuses a start
    // in the past by the REAL clock (schedule.slot_start_in_past): with `Now` fixed at 2026-10-16 12:00Z, «Now + 5 h» turned
    // into the past at 17:00Z that day and every pull request's CI went red, and «Now + 1 day» would have done the same at
    // noon the next day. The client under test still runs on FixedClock(Now), so every offset below means what it did.
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private sealed class Fixture
    {
        public required ClassRosterClient Client { get; init; }
        public required IBookingRepository Bookings { get; init; }
        public required ScheduleSlot Slot { get; init; }
        public required PlatformActorId Teacher { get; init; }
        public required PlatformActorId Host { get; init; }
        public required Client Anna { get; init; }
        public required Client Olha { get; init; }
        public required BookingAggregate AnnaBooking { get; init; }
    }

    private static Fixture Setup(
        IReadOnlyList<ScheduleSlot>? annasOtherSlots = null, TenantId? slotTenant = null, bool olhaCancelled = false,
        bool annaPaidInCash = false, bool olhaOnMembership = false, bool teacherIsHost = false, long? annaOwesUnpaid = null, bool routeByOwner = false, bool slotInHall = false, Membership? olhasMembership = null, bool olhaPaysAtStudio = false,
        Func<Client, Guid, IReadOnlyList<StudentVisitRef>>? annasVisits = null, IReadOnlyList<ScheduleSlot>? attendedSlots = null)
    {
        var teacher = PlatformActorId.New();
        var host = PlatformActorId.New();
        var start = Now.AddDays(1);
        var slot = ScheduleSlot.Create(
            slotTenant ?? Studio, "Hatha", new TimeRange(start, start.AddHours(1)), 10, "Hatha",
            hallId: slotInHall ? new HallId(Guid.NewGuid()) : null, ownedBy: SlotOwner.Practitioner(teacher));
        var slotId = new BookingSlotId(slot.Id.Value);

        var anna = Client.Create(Studio, "Анна", "Коваль", gdprConsentGiven: true);
        var olha = Client.Create(Studio, "Ольга", "Мельник", gdprConsentGiven: true);

        BookingAggregate Book(Client c, Guid? membershipId = null, AttributionInfo? attribution = null, BookedThrough? bookedThrough = null)
        {
            var b = BookingAggregate.Create(
                Studio, new BookingClientId(c.Id.Value), slotId, tenantSuspended: false, bookerIsSlotInstructor: false,
                slotStatusIsBookingOpen: true, slotStartUtc: start, nowUtc: Now, attribution: attribution, membershipId: membershipId, bookedThrough: bookedThrough);
            b.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
            return b;
        }

        var annaBooking = Book(anna, attribution: AttributionInfo.Capture("qr", "flowos", null, null, null, null), bookedThrough: BookedThrough.PublicPage);
        annaBooking.SetStudentNote("коліно", Now);
        var olhaBooking = Book(olha, membershipId: olhasMembership is not null ? olhasMembership.Id.Value : olhaOnMembership ? Guid.NewGuid() : null, attribution: AttributionInfo.Capture("instagram", null, null, null, null, null), bookedThrough: BookedThrough.App);
        if (olhaPaysAtStudio)
            olhaBooking.ChoosePayAtStudio();
        if (olhaCancelled)
            olhaBooking.Cancel(Now, start, TimeSpan.FromHours(2), "client_request");

        var otherIds = (annasOtherSlots ?? []).Select(s => new BookingSlotId(s.Id.Value)).ToList();
        var bookings = Substitute.For<IBookingRepository>();
        bookings.GetBySlotAsync(Arg.Any<TenantId>(), slotId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<BookingAggregate>>([annaBooking, olhaBooking]));
        bookings.GetActiveSlotIdsByClientsAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<BookingClientId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<BookingClientId, IReadOnlyList<BookingSlotId>>>(
                new Dictionary<BookingClientId, IReadOnlyList<BookingSlotId>> { [new BookingClientId(anna.Id.Value)] = otherIds }));

        var waitlist = Substitute.For<IWaitlistRepository>();
        waitlist.GetQueuedBySlotAsync(Arg.Any<TenantId>(), slotId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<WaitlistEntry>>([]));

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<ScheduleSlot?>(slot));
        slots.GetByIdsAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<ScheduleSlotId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ScheduleSlot>>((annasOtherSlots ?? []).Concat(attendedSlots ?? []).ToList()));

        var clients = Substitute.For<IClientRepository>();
        clients.GetByIdsAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<CrmClientId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<Client>>([anna, olha]));

        var hosts = Substitute.For<ITenantHostResolver>();
        hosts.IsHostOfTenantAsync(Studio, host, Arg.Any<CancellationToken>()).Returns(true);
        if (teacherIsHost)
            hosts.IsHostOfTenantAsync(Studio, teacher, Arg.Any<CancellationToken>()).Returns(true);

        var orders = Substitute.For<IOrderRepository>();
        var payments = Substitute.For<IPaymentRepository>();
        if (annaPaidInCash)
        {
            var ref1 = BookingPaymentOrderId.For(annaBooking.Id.Value);
            var order = Order.Create(
                Studio, ConnectionOwner.Studio(Studio), PaymentClientId.ForCrmClient(anna.Id.Value), ref1, 45000, "Hatha", Now);
            var cash = Payment.Create(
                Studio, order.Id, order.ClientId, "desk-" + Guid.NewGuid(), 45000, "Desk payment", SettlementKind.Cash);
            cash.MarkCompleted("{}", Now);
            orders.FindBySubjectRefAsync(Studio, ref1, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Order?>(order));
            payments.GetByOrderAsync(order.Id, Studio, Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyList<Payment>>([cash]));
        }

        if (annaOwesUnpaid is { } due)
        {
            var ref1 = BookingPaymentOrderId.For(annaBooking.Id.Value);
            var order = Order.Create(Studio, ConnectionOwner.Studio(Studio), PaymentClientId.ForCrmClient(anna.Id.Value), ref1, due, "Hatha", Now);
            orders.FindBySubjectRefAsync(Studio, ref1, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Order?>(order));
            payments.GetByOrderAsync(order.Id, Studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Payment>>([]));
        }

        var services = new ServiceCollection();
        services.AddSingleton(orders);
        services.AddSingleton(payments);
        services.AddScoped<GetPaymentStatusByOrderIdQueryHandler>();
        services.AddSingleton(bookings);
        services.AddSingleton(waitlist);
        services.AddSingleton(slots);
        services.AddSingleton(Substitute.For<IStudioInstructorRepository>());
        services.AddSingleton(Substitute.For<FlowOS.Web.Profile.IPersonAvatarClient>());
        services.AddSingleton(clients);
        services.AddSingleton(hosts);
        var gate = Substitute.For<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>();
        gate.IsEnabled(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.BookingRouteByOwner).Returns(routeByOwner);
        services.AddSingleton(gate);
        var membershipRepository = Substitute.For<IMembershipRepository>();
        if (olhasMembership is not null)
            membershipRepository.FindAsync(olhasMembership.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<Membership?>(olhasMembership));
        services.AddSingleton(membershipRepository);
        services.AddScoped<GetClassRosterHandler>();
        services.AddScoped<GetSlotStudentNotesHandler>();
        services.AddScoped<IsActorSlotInstructorHandler>();
        var occurrences = Substitute.For<IActOccurrenceRepository>();
        occurrences.ListStudentVisitsInTenantAsync(slot.TenantId!.Value, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(annasVisits?.Invoke(anna, slot.Id.Value) ?? []));
        services.AddSingleton(occurrences);
        services.AddScoped<GetStudentVisitsInTenantQueryHandler>();
        var provider = services.BuildServiceProvider();

        return new Fixture
        {
            Client = new ClassRosterClient(provider.GetRequiredService<IServiceScopeFactory>(), new FixedClock(Now)),
            Bookings = bookings,
            Slot = slot,
            Teacher = teacher,
            Host = host,
            Anna = anna,
            Olha = olha,
            AnnaBooking = annaBooking
        };
    }

    private static ScheduleSlot PastSlot(DateTimeOffset start)
        => ScheduleSlot.CreateHistoricalFixture(Studio, "Hatha", new TimeRange(start, start.AddHours(1)), 10, "Hatha", hallId: null);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    // #12188 layer 4 (review of #12205) — an unpaid seat carries its order's due for the space's «Відмітити оплату на місці» (a first-visit 150 ₴, whatever the class costs), stays unpaid rather
    // than part-paid, and the leader's roster carries no sum.
    [Fact]
    public async Task AnUnpaidSeat_CarriesItsOrdersDue_ForTheSpaceOnly()
    {
        var f = Setup(annaOwesUnpaid: 15000);

        var host = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Host, CancellationToken.None);
        var leader = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Teacher, CancellationToken.None);

        var anna = host!.Rows.Single(r => r.ClientId == f.Anna.Id.Value);
        Assert.Equal(BookingPaymentMark.AwaitingPayment, anna.Payment);
        Assert.Equal(15000, anna.DueKopecks);
        Assert.Equal(0, anna.OwedKopecks);
        Assert.Equal(0, anna.PaidKopecks);
        Assert.Equal(0, host.Rows.Single(r => r.ClientId == f.Olha.Id.Value).DueKopecks);
        Assert.All(leader!.Rows, r => Assert.Equal(0, r.DueKopecks));
    }

    // D52-X69 (#12188; board EventMoveStudent) — a seat whose person has a proposal to move waiting for an answer says so, for the space only; the proposal itself is not a row.
    [Fact]
    public async Task ASeatWithAnOpenProposalToMove_CarriesItsId_ForTheSpaceOnly()
    {
        var f = Setup();
        var proposal = BookingAggregate.ProposeTransfer(
            PlatformActorId.New(), PlatformActorId.New(), f.AnnaBooking.Subject, f.AnnaBooking.Id, Now.AddDays(1), Studio, new BookingSlotId(Guid.NewGuid()),
            studentIsSlotInstructor: false, slotStatusIsBookingOpen: true, Now.AddDays(3), Now);
        f.Bookings.GetOpenTransferProposalsForBookingsAsync(Arg.Any<IReadOnlyCollection<FlowOS.Modules.Booking.Domain.ValueObjects.BookingId>>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<BookingAggregate>>([proposal]));

        var host = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Host, CancellationToken.None);
        var leader = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Teacher, CancellationToken.None);

        Assert.Equal(proposal.Id.Value, host!.Rows.Single(r => r.ClientId == f.Anna.Id.Value).TransferProposalId);
        Assert.Null(host.Rows.Single(r => r.ClientId == f.Olha.Id.Value).TransferProposalId);
        Assert.Equal(2, host.Rows.Count);
        Assert.All(leader!.Rows, r => Assert.Null(r.TransferProposalId));
    }

    [Fact]
    public async Task TheLeader_SeesNamesAndTheNote_AndTheCounts()
    {
        var f = Setup();

        var view = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Teacher, CancellationToken.None);

        Assert.NotNull(view);
        Assert.Equal(ClassRosterRole.Leader, view.Role);
        Assert.Equal(10, view.Capacity);
        Assert.Equal(2, view.Registered);
        Assert.Equal(0, view.Queued);
        Assert.Equal("Анна Коваль", view.Rows.Single(r => r.ClientId == f.Anna.Id.Value).Name);
        Assert.Equal("коліно", view.Rows.Single(r => r.ClientId == f.Anna.Id.Value).Note);
        Assert.Null(view.Rows.Single(r => r.ClientId == f.Olha.Id.Value).Note);
    }

    [Fact]
    public async Task TheStudiosHost_WhoDoesNotLeadTheClass_SeesTheRoster_ButNoNotes()
    {
        var f = Setup();

        var view = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Host, CancellationToken.None);

        Assert.NotNull(view);
        Assert.Equal(ClassRosterRole.Space, view.Role);
        Assert.Equal(2, view.Rows.Count);
        Assert.All(view.Rows, r => Assert.Null(r.Note));
    }

    // #7673 (R1, R3, D52-X10 Q4) — the space never gets a row of a confidential class, and a count only from three; the leader keeps the roster.
    private static void BookByActor(Fixture f, int people)
    {
        var slotId = new BookingSlotId(f.Slot.Id.Value);
        var start = f.Slot.ScheduledRange.StartUtc;
        var list = new List<BookingAggregate> { f.AnnaBooking };
        list.AddRange(Enumerable.Range(0, people).Select(_ =>
        {
            var b = BookingAggregate.CreateForActorOnTenantSlot(
                PlatformActorId.New(), Studio, slotId, slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
                slotStartUtc: start, nowUtc: Now, attribution: null);
            b.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
            return b;
        }));
        f.Bookings.GetBySlotAsync(Arg.Any<TenantId>(), slotId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<BookingAggregate>>(list));
    }

    [Fact]
    public async Task AConfidentialClass_GivesTheSpaceNoRowsAndNoNumber_BelowThree()
    {
        var f = Setup();
        f.Slot.SetConfidential(true, leaderOwnsTheData: true, hasBookings: false);
        BookByActor(f, people: 1);

        var view = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Host, CancellationToken.None);

        Assert.NotNull(view);
        Assert.True(view.Concealed);
        Assert.True(view.FewerThanMinimum);
        Assert.Equal(0, view.Registered);
        Assert.Empty(view.Rows);
        Assert.Empty(view.Queue);
        Assert.Null(view.PaidKopecks);
    }

    [Fact]
    public async Task AConfidentialClass_GivesTheSpaceTheCountFromThree_CountingClientsAndPeopleOfTheirOwnRoute()
    {
        var f = Setup();
        f.Slot.SetConfidential(true, leaderOwnsTheData: true, hasBookings: false);
        BookByActor(f, people: 2);

        var view = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Host, CancellationToken.None);

        Assert.NotNull(view);
        Assert.True(view.Concealed);
        Assert.False(view.FewerThanMinimum);
        Assert.Equal(3, view.Registered);
        Assert.Empty(view.Rows);
    }

    // #7680 (DEC-355 item 6): a practitioner's class in the studio's hall, booked through the renter's own route, is the renter's — the hall's owner sees how many are coming and nothing else.
    [Fact]
    public async Task ARentedClass_GivesTheOwnerOfTheHallTheCountOnly_NoRowsNoQueueNoMoney()
    {
        var f = Setup(routeByOwner: true);
        BookByActor(f, people: 2);

        var view = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Host, CancellationToken.None);

        Assert.NotNull(view);
        Assert.True(view.HallCountOnly);
        Assert.False(view.Concealed);
        Assert.False(view.FewerThanMinimum);
        Assert.Equal(3, view.Registered);
        Assert.Empty(view.Rows);
        Assert.Empty(view.Queue);
        Assert.Null(view.PaidKopecks);
        Assert.Equal(0, view.Paid + view.Awaiting + view.OnMembership);
    }

    // D52-X85 (INV-PRIV-003) — below three the hall's owner reads «менше 3», never the 2 that a number would give away.
    [Fact]
    public async Task ARentedClass_HidesTheNumberFromTheOwnerOfTheHall_BelowThree()
    {
        var f = Setup(routeByOwner: true);
        BookByActor(f, people: 1);

        var view = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Host, CancellationToken.None);

        Assert.NotNull(view);
        Assert.True(view.HallCountOnly);
        Assert.True(view.FewerThanMinimum);
        Assert.Equal(0, view.Registered);
    }

    [Fact]
    public async Task ARentedClass_StillGivesItsLeaderTheRoster_AndRefusesTheHallOwnerTheContactAndTheCancel()
    {
        var f = Setup(routeByOwner: true);

        var leader = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Teacher, CancellationToken.None);
        var contact = await f.Client.GetContactAsync(Studio.Value, f.Slot.Id.Value, f.AnnaBooking.Id.Value, f.Host, asTeacher: false, CancellationToken.None);
        var cancelled = await f.Client.CancelBySpaceAsync(Studio.Value, f.Slot.Id.Value, f.AnnaBooking.Id.Value, f.Host, CancellationToken.None);

        Assert.NotNull(leader);
        Assert.False(leader.HallCountOnly);
        Assert.Equal(2, leader.Rows.Count);
        Assert.Null(contact);
        Assert.False(cancelled);
    }

    // #7680 layer 3 — «Скасувати оренду» is the hall owner's alone. Every refusal below stops BEFORE the operation is asked for (it is not registered here, so reaching it would throw).
    [Fact]
    public async Task TheRentalCancel_IsRefusedToTheLeaderAndToAStranger_BeforeAnyRentalIsRead()
    {
        // The slot is in a hall and the leasing stores are not registered: a refusal that came AFTER the host check would reach the rental read and throw instead of answering false.
        var f = Setup(routeByOwner: true, slotInHall: true);

        var byLeader = await f.Client.CancelRentalAsync(Studio.Value, f.Slot.Id.Value, f.Teacher, CancellationToken.None);
        var byStranger = await f.Client.CancelRentalAsync(Studio.Value, f.Slot.Id.Value, PlatformActorId.New(), CancellationToken.None);

        Assert.False(byLeader);
        Assert.False(byStranger);
    }

    [Fact]
    public async Task TheRentalCancel_IsRefusedToTheHost_ForAClassWhoseRentalIsNotFound()
    {
        var f = Setup(routeByOwner: true);

        Assert.False(await f.Client.CancelRentalAsync(Studio.Value, f.Slot.Id.Value, f.Host, CancellationToken.None));
    }

    [Fact]
    public async Task TheRentalCancel_IsRefusedForAClassThatIsNotARentedOne()
    {
        var f = Setup(routeByOwner: false);

        Assert.False(await f.Client.CancelRentalAsync(Studio.Value, f.Slot.Id.Value, f.Host, CancellationToken.None));
    }

    [Fact]
    public async Task AConfidentialClass_StillGivesItsLeaderTheRoster()
    {
        var f = Setup();
        f.Slot.SetConfidential(true, leaderOwnsTheData: true, hasBookings: false);

        var view = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Teacher, CancellationToken.None);

        Assert.NotNull(view);
        Assert.False(view.Concealed);
        Assert.Equal(2, view.Rows.Count);
    }

    [Fact]
    public async Task AStranger_GetsNull_AndTheBookingModuleIsNotAsked()
    {
        var f = Setup();

        var view = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, PlatformActorId.New(), CancellationToken.None);

        Assert.Null(view);
        await f.Bookings.DidNotReceive().GetBySlotAsync(
            Arg.Any<TenantId>(), Arg.Any<BookingSlotId>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AClassOfAnotherStudio_IsNotFoundForThisStudiosLeader()
    {
        var f = Setup(slotTenant: TenantId.New());

        var view = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Teacher, CancellationToken.None);

        Assert.Null(view);
    }

    [Fact]
    public async Task ACancelledBooking_IsNotOnTheRoster()
    {
        var f = Setup(olhaCancelled: true);

        var view = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Teacher, CancellationToken.None);

        Assert.NotNull(view);
        Assert.Equal(f.Anna.Id.Value, Assert.Single(view.Rows).ClientId);
    }

    [Fact]
    public async Task FirstTime_IsFalse_OnlyWhenAnEarlierClassHasAlreadyStarted()
    {
        var f = Setup(annasOtherSlots: [PastSlot(Now.AddDays(-3))]);
        var view = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Teacher, CancellationToken.None);

        Assert.False(view!.Rows.Single(r => r.ClientId == f.Anna.Id.Value).FirstTime);
        Assert.True(view.Rows.Single(r => r.ClientId == f.Olha.Id.Value).FirstTime);
    }

    [Fact]
    public async Task FirstTime_StaysTrue_WhenTheOtherBookingIsForAClassThatHasNotHappenedYet()
    {
        var earlierButFuture = ScheduleSlot.Create(
            Studio, "Hatha", new TimeRange(Now.AddHours(5), Now.AddHours(6)), 10, "Hatha", hallId: null);
        var f = Setup(annasOtherSlots: [earlierButFuture]);

        var view = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Teacher, CancellationToken.None);

        Assert.True(view!.Rows.Single(r => r.ClientId == f.Anna.Id.Value).FirstTime);
    }

    // #7330 — a visit is what Attendance recorded, under either of the two subjects a person has (DEC-057): a walk-in who never booked is not new.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FirstTime_IsFalse_WhenAnEarlierClassWasAttendedWithoutABooking(bool underTheAccount)
    {
        var past = PastSlot(Now.AddDays(-3));
        var account = PlatformActorId.New();
        var f = Setup(
            attendedSlots: [past],
            annasVisits: (anna, _) =>
            {
                if (underTheAccount)
                    anna.Link(account);
                return [new StudentVisitRef(underTheAccount ? TrustSubjectRef.From(account) : TrustSubjectRef.From(Studio, new AttendanceClientId(anna.Id.Value)), past.Id.Value)];
            });

        var view = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Teacher, CancellationToken.None);

        Assert.False(view!.Rows.Single(r => r.ClientId == f.Anna.Id.Value).FirstTime);
        Assert.True(view.Rows.Single(r => r.ClientId == f.Olha.Id.Value).FirstTime);
    }

    [Fact]
    public async Task FirstTime_StaysTrue_WhenTheOnlyVisitIsThisClassOrALaterOne()
    {
        var later = ScheduleSlot.Create(Studio, "Hatha", new TimeRange(Now.AddDays(5), Now.AddDays(5).AddHours(1)), 10, "Hatha", hallId: null);
        var f = Setup(
            attendedSlots: [later],
            annasVisits: (anna, thisSlot) =>
            [
                new StudentVisitRef(TrustSubjectRef.From(Studio, new AttendanceClientId(anna.Id.Value)), thisSlot),
                new StudentVisitRef(TrustSubjectRef.From(Studio, new AttendanceClientId(anna.Id.Value)), later.Id.Value),
            ]);

        var view = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Teacher, CancellationToken.None);

        Assert.True(view!.Rows.Single(r => r.ClientId == f.Anna.Id.Value).FirstTime);
    }

    [Fact]
    public async Task AMembershipSeatCarriesTheVisitsUsedAndIssued_AnUnlimitedOneAndASeatWithNoneCarryNothing()
    {
        var counted = Membership.Create(Studio, new MembershipClientId(Guid.NewGuid()), "Місяць", 8, Now.AddDays(-30), Now.AddDays(30), purchasedAt: Now.AddDays(-30));
        for (var i = 0; i < 3; i++)
            Assert.True(counted.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), DateOnly.FromDateTime(Now.UtcDateTime), Now));
        var unlimited = Membership.Create(Studio, new MembershipClientId(Guid.NewGuid()), "Безліміт", 0, Now.AddDays(-30), Now.AddDays(30), isUnlimited: true, purchasedAt: Now.AddDays(-30));

        var f = Setup(olhasMembership: counted);
        var view = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Host, CancellationToken.None);
        var olha = view!.Rows.Single(r => r.ClientId == f.Olha.Id.Value);
        Assert.Equal((3, 8), (olha.MembershipUsed, olha.MembershipTotal));
        Assert.Null(view.Rows.Single(r => r.ClientId == f.Anna.Id.Value).MembershipUsed);

        var unlimitedView = await Setup(olhasMembership: unlimited).Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Host, CancellationToken.None);
        Assert.Null(unlimitedView?.Rows.SingleOrDefault(r => r.Payment == BookingPaymentMark.Membership)?.MembershipTotal);
    }

    [Fact]
    public async Task ASeatThatChoseToPayAtTheStudio_ReachesTheRowAsPayAtStudio_AndTheOtherDoesNot()
    {
        var f = Setup(olhaPaysAtStudio: true);

        var view = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Host, CancellationToken.None);

        Assert.True(view!.Rows.Single(r => r.ClientId == f.Olha.Id.Value).PayAtStudio);
        Assert.False(view.Rows.Single(r => r.ClientId == f.Anna.Id.Value).PayAtStudio);
    }

    [Fact]
    public async Task ThePaymentMarkIsTheBookingCardsOwn_CashIsPaid_AMembershipSeatIsNotMoney()
    {
        var f = Setup(annaPaidInCash: true, olhaOnMembership: true);

        var view = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Host, CancellationToken.None);

        Assert.Equal(BookingPaymentMark.Paid, view!.Rows.Single(r => r.ClientId == f.Anna.Id.Value).Payment);
        Assert.Equal(BookingPaymentMark.Membership, view.Rows.Single(r => r.ClientId == f.Olha.Id.Value).Payment);
        Assert.Equal(1, view.Paid);
        Assert.Equal(1, view.OnMembership);
        Assert.Equal(45000, view.PaidKopecks);
    }

    [Fact]
    public async Task TheSourceAndTheSum_AreTheSpacesFields_TheLeaderDoesNotGetThem()
    {
        var f = Setup(annaPaidInCash: true);

        var forSpace = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Host, CancellationToken.None);
        var forLeader = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Teacher, CancellationToken.None);

        // #7635 — the entry point's mark wins over the door (Anna came by the QR and booked on /s); a campaign that is no entry point leaves the door (Olha: Instagram, then the app).
        Assert.Equal(RosterEntryPoint.Qr, forSpace!.Rows.Single(r => r.ClientId == f.Anna.Id.Value).Source);
        Assert.Equal(RosterEntryPoint.App, forSpace.Rows.Single(r => r.ClientId == f.Olha.Id.Value).Source);
        Assert.NotNull(forSpace.PaidKopecks);
        Assert.All(forLeader!.Rows, r => Assert.Null(r.Source));
        Assert.Null(forLeader.PaidKopecks);
        Assert.Equal(1, forLeader.Paid);
    }

    // Board EventOwnerLeads (DEC-377 / #8350): the owner of the space who leads the class herself is ONE roster — the notes of the leader united with the sum and the source of the space.
    [Fact]
    public async Task TheHost_WhoAlsoLeadsTheClass_GetsTheLeadersNotes_AndTheSpacesSumAndSource()
    {
        var f = Setup(annaPaidInCash: true, teacherIsHost: true);

        var view = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Teacher, CancellationToken.None);

        Assert.NotNull(view);
        Assert.Equal(ClassRosterRole.LeaderAndSpace, view.Role);
        var anna = view.Rows.Single(r => r.ClientId == f.Anna.Id.Value);
        Assert.Equal("коліно", anna.Note);
        Assert.Equal(RosterEntryPoint.Qr, anna.Source);
        Assert.Equal(45000, view.PaidKopecks);
        Assert.Equal(1, view.Paid);
    }
}
