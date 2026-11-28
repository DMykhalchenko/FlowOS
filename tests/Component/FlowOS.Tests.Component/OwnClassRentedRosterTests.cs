// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Payments;
using FlowOS.Web.Profile;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using BookingSubjectKind = FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind;

namespace FlowOS.Tests.Component;

// #11698 (DEC-355 item 6, DEC-362 B-5) — the owner's booked list of a class held in a RENTED hall. The students, their payments, their notes and the queue are the renter's. The cases that matter: who is
// answered (the owner, while the class is booked by the actor route), whose bookings are listed (the hall tenant's actor bookings, never a studio's client booking), and where each fact comes from.
public sealed class OwnClassRentedRosterTests
{
    private static readonly DateTimeOffset Start = new(2099, 3, 14, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = Start.AddDays(-1);

    private sealed class Fixture
    {
        private readonly TenantId _studio = TenantId.New();
        private readonly Dictionary<string, Order> _orders = [];
        private readonly Dictionary<OrderId, List<Payment>> _payments = [];

        public PlatformActorId Teacher { get; } = PlatformActorId.New();
        public PlatformActorId Anna { get; } = PlatformActorId.New();
        public PlatformActorId Olha { get; } = PlatformActorId.New();
        public PlatformActorId FirstWaiting { get; } = PlatformActorId.New();
        public PlatformActorId SecondWaiting { get; } = PlatformActorId.New();
        public ScheduleSlot Slot { get; }
        public OwnClassRosterClient Client { get; }

        public Fixture(bool routeByOwner = true, bool confidential = false, bool studiosOwn = false, long? price = 35_000)
        {
            Slot = ScheduleSlot.Create(
                _studio, "Йога в залі", new TimeRange(Start, Start.AddHours(1)), 2, "Yoga",
                hallId: null, priceKopecks: price, location: "Камерний зал", ownedBy: studiosOwn ? null : SlotOwner.Practitioner(Teacher));
            if (confidential)
                Slot.SetConfidential(true, leaderOwnsTheData: true, hasBookings: false);
            var slotId = new BookingSlotId(Slot.Id.Value);

            var anna = Booked(Anna, slotId);
            anna.SetStudentNote("Болить спина", Now);
            var olha = Booked(Olha, slotId);
            var studiosClient = BookingAggregate.Create(_studio, new BookingClientId(Guid.NewGuid()), slotId, tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: Start, nowUtc: Now);
            studiosClient.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
            studiosClient.SetStudentNote("Клієнт студії", Now);
            IReadOnlyList<BookingAggregate> rows = [anna, olha, studiosClient];

            var bookings = Substitute.For<IBookingRepository>();
            bookings.GetBySlotIdsAsync(Arg.Any<IReadOnlyCollection<BookingSlotId>>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(rows));
            bookings.GetBySlotAsync(_studio, slotId, Arg.Any<CancellationToken>()).Returns(Task.FromResult(rows));

            if (price is { } owed)
            {
                Pay(anna, owed, settled: true);
                Pay(olha, owed, settled: false);
            }

            var orders = Substitute.For<IOrderRepository>();
            orders.FindBySubjectRefAsync(_studio, Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(call => Task.FromResult(_orders.GetValueOrDefault(call.ArgAt<string>(1))));
            var payments = Substitute.For<IPaymentRepository>();
            payments.GetByOrderAsync(Arg.Any<OrderId>(), _studio, Arg.Any<CancellationToken>())
                .Returns(call => Task.FromResult<IReadOnlyList<Payment>>(_payments.GetValueOrDefault(call.ArgAt<OrderId>(0)) ?? []));

            // Returned out of order on purpose: the queue is drawn by position.
            IReadOnlyList<WaitlistEntry> queued =
            [
                Waiting(BookingSubject.OfActor(SecondWaiting), slotId, 3),
                Waiting(BookingSubject.OfClient(new BookingClientId(Guid.NewGuid())), slotId, 2),
                Waiting(BookingSubject.OfActor(FirstWaiting), slotId, 1),
            ];
            var waitlist = Substitute.For<IWaitlistRepository>();
            waitlist.GetQueuedBySlotAsync(_studio, slotId, Arg.Any<CancellationToken>()).Returns(Task.FromResult(queued));

            var slots = Substitute.For<IScheduleSlotRepository>();
            slots.FindByIdAsync(Slot.Id, Arg.Any<CancellationToken>()).Returns(Slot);

            var students = Substitute.For<IStudentClient>();
            students.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
                .Returns(call => new StudentProfileDto(Guid.NewGuid(), call.ArgAt<PlatformActorId>(0).Value, NameOf(call.ArgAt<PlatformActorId>(0)), "Active", [], false, null, Now));

            var faces = Substitute.For<IPersonAvatarClient>();
            faces.GetManyAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, string>());

            var services = new ServiceCollection();
            services.AddSingleton(bookings);
            services.AddSingleton(orders);
            services.AddSingleton(payments);
            services.AddSingleton(waitlist);
            services.AddSingleton(slots);
            services.AddSingleton(students);
            services.AddSingleton(faces);
            services.AddSingleton<IReleaseFlagGate>(routeByOwner ? new OnlyReleaseFlagGate(ReleaseFlags.BookingRouteByOwner) : new OffReleaseFlagGate());
            services.AddScoped<GetVenuelessClassRosterHandler>();
            services.AddScoped<GetSlotStudentNotesHandler>();
            services.AddScoped<GetSlotWaitlistQueryHandler>();
            services.AddScoped(sp => new GetPaymentStatusByOrderIdQueryHandler(sp.GetRequiredService<IPaymentRepository>(), sp.GetRequiredService<IOrderRepository>()));

            Client = new OwnClassRosterClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
        }

        private string NameOf(PlatformActorId actor) =>
            actor == Anna ? "Анна Мороз" : actor == Olha ? "Ольга Бондар" : actor == FirstWaiting ? "Перша в черзі" : "Друга в черзі";

        private BookingAggregate Booked(PlatformActorId person, BookingSlotId slot)
        {
            var booking = BookingAggregate.CreateForActorOnTenantSlot(person, _studio, slot, slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: Start, nowUtc: Now);
            booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
            return booking;
        }

        private WaitlistEntry Waiting(BookingSubject who, BookingSlotId slot, int position) =>
            WaitlistEntry.Join(
                _studio, who, slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: position,
                slotStartUtc: Start, nowUtc: Now, bookerHasActiveBooking: false);

        private void Pay(BookingAggregate booking, long kopecks, bool settled)
        {
            var reference = BookingPaymentOrderId.For(booking.Id.Value);
            var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
            var order = Order.Create(_studio, ConnectionOwner.Practitioner(Teacher), client, reference, kopecks, "class", Now);
            _orders[reference] = order;
            if (!settled)
                return;

            var payment = Payment.Create(_studio, order.Id, client, reference, kopecks, "class");
            payment.MarkCompleted("callback", Now);
            _payments[order.Id] = [payment];
        }
    }

    [Fact]
    public async Task TheOwner_ReadsOnlyThePeopleOfTheActorRoute_NeverAStudiosClient()
    {
        var f = new Fixture();

        var view = (await f.Client.GetAsync(f.Slot.Id.Value, f.Teacher, CancellationToken.None))!;

        Assert.Equal(["Анна Мороз", "Ольга Бондар"], view.Rows.Select(r => r.Name).Order(StringComparer.Ordinal));
        Assert.Equal(2, view.Registered);
    }

    [Fact]
    public async Task EachRow_CarriesItsOrdersMark_AndTheSumIsWhatWasPaid()
    {
        var f = new Fixture();

        var view = (await f.Client.GetAsync(f.Slot.Id.Value, f.Teacher, CancellationToken.None))!;

        Assert.Equal(BookingPaymentMark.Paid, view.Rows.Single(r => r.Name == "Анна Мороз").Payment);
        Assert.Equal(BookingPaymentMark.AwaitingPayment, view.Rows.Single(r => r.Name == "Ольга Бондар").Payment);
        Assert.Equal(0, view.Rows.Single(r => r.Name == "Ольга Бондар").PaidKopecks);
        Assert.Equal(1, view.Paid);
        Assert.Equal(1, view.Awaiting);
        Assert.Equal(35_000, view.PaidKopecks);
    }

    [Fact]
    public async Task ANote_IsReadOnItsOwnRow()
    {
        var f = new Fixture();

        var view = (await f.Client.GetAsync(f.Slot.Id.Value, f.Teacher, CancellationToken.None))!;

        Assert.Equal("Болить спина", view.Rows.Single(r => r.Name == "Анна Мороз").Note);
        Assert.Null(view.Rows.Single(r => r.Name == "Ольга Бондар").Note);
    }

    // A studio client holding place 2 is not listed, and the others keep the places they are shown themselves.
    [Fact]
    public async Task TheQueue_IsThePeopleWaiting_ByTheirOwnPosition_WithoutAStudiosClient()
    {
        var f = new Fixture();

        var view = (await f.Client.GetAsync(f.Slot.Id.Value, f.Teacher, CancellationToken.None))!;

        Assert.Equal(2, view.Queued);
        Assert.Equal(["Перша в черзі", "Друга в черзі"], view.Queue.Select(q => q.Name));
        Assert.Equal([1, 3], view.Queue.Select(q => q.Position));
    }

    [Fact]
    public async Task AFreeClass_HasNoSum()
    {
        var f = new Fixture(price: null);

        var view = (await f.Client.GetAsync(f.Slot.Id.Value, f.Teacher, CancellationToken.None))!;

        Assert.Null(view.PaidKopecks);
        Assert.All(view.Rows, r => Assert.Equal(BookingPaymentMark.None, r.Payment));
    }

    // #7673 — a confidential class is booked by the actor route whatever the flag says, so its people are the owner's with the flag off too.
    [Fact]
    public async Task AConfidentialClass_IsTheOwners_WithTheFlagOff()
    {
        var f = new Fixture(routeByOwner: false, confidential: true);

        var view = await f.Client.GetAsync(f.Slot.Id.Value, f.Teacher, CancellationToken.None);

        Assert.Equal(2, view!.Registered);
    }

    [Fact]
    public async Task WithTheFlagOff_TheOwnerReadsNothing()
    {
        var f = new Fixture(routeByOwner: false);

        Assert.Null(await f.Client.GetAsync(f.Slot.Id.Value, f.Teacher, CancellationToken.None));
    }

    [Fact]
    public async Task AStranger_ABookedPerson_AndAStudiosOwnClass_ReadNothing()
    {
        var f = new Fixture();
        var studios = new Fixture(studiosOwn: true);

        Assert.Null(await f.Client.GetAsync(f.Slot.Id.Value, PlatformActorId.New(), CancellationToken.None));
        Assert.Null(await f.Client.GetAsync(f.Slot.Id.Value, f.Anna, CancellationToken.None));
        Assert.Null(await studios.Client.GetAsync(studios.Slot.Id.Value, studios.Teacher, CancellationToken.None));
    }
}
