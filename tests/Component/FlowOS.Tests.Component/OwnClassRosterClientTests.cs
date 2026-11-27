// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Profile;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #10828 layer 3g (D52-X43) — the roster of the teacher's own class that has NO studio. Its bookings carry no tenant and no CRM client; the person who booked is a platform actor. The cases that matter:
// only the class's own owner is answered, the people come from their own profiles, a cancelled booking has left, a booking that belongs to a studio is not this read's, and what the class has no source for
// (notes, «вперше», payment, a queue, a sum for a class with no price) is not made up.
public sealed class OwnClassRosterClientTests
{
    // One fixed anchor, far ahead: ScheduleSlot.Create refuses a start in the past by the real clock, and the bookings are made «the day before» it.
    private static readonly DateTimeOffset Start = new(2099, 3, 14, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = Start.AddDays(-1);

    private sealed class Fixture
    {
        public required OwnClassRosterClient Client { get; init; }
        public required ScheduleSlot Slot { get; init; }
        public required PlatformActorId Teacher { get; init; }
        public required PlatformActorId Anna { get; init; }
    }

    private static BookingAggregate Booked(PlatformActorId person, BookingSlotId slot)
    {
        var booking = BookingAggregate.CreateForVenuelessEvent(person, slot, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: Start, nowUtc: Now);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
        return booking;
    }

    private static Fixture Setup(long? price = null, bool olhaCancelled = false, bool slotHasStudio = false, bool addAStudiosBooking = false, bool markAnnaPaid = false)
    {
        var teacher = PlatformActorId.New();
        var slot = ScheduleSlot.Create(
            slotHasStudio ? TenantId.New() : null, "Йога в парку", new TimeRange(Start, Start.AddHours(1)), 10, "Yoga",
            hallId: null, priceKopecks: price, location: "Парк Шевченка", ownedBy: SlotOwner.Practitioner(teacher));
        var slotId = new BookingSlotId(slot.Id.Value);

        var anna = PlatformActorId.New();
        var olha = PlatformActorId.New();
        var annaBooking = Booked(anna, slotId);
        var olhaBooking = Booked(olha, slotId);
        if (markAnnaPaid)
            annaBooking.MarkPaidOnSite(Now);
        if (olhaCancelled)
            olhaBooking.Cancel(Now, Start, TimeSpan.FromHours(2), "client_request");

        var rows = new List<BookingAggregate> { annaBooking, olhaBooking };
        if (addAStudiosBooking)
        {
            var studiosBooking = BookingAggregate.Create(
                TenantId.New(), new BookingClientId(Guid.NewGuid()), slotId, tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: Start, nowUtc: Now);
            studiosBooking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
            rows.Add(studiosBooking);
        }

        var bookings = Substitute.For<IBookingRepository>();
        bookings.GetBySlotIdsAsync(Arg.Any<IReadOnlyCollection<BookingSlotId>>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<BookingAggregate>>(rows));

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);

        var students = Substitute.For<IStudentClient>();
        students.GetOwnProfileAsync(anna, Arg.Any<CancellationToken>()).Returns(new StudentProfileDto(Guid.NewGuid(), anna.Value, "Анна Мороз", "Active", [], false, null, Now));
        students.GetOwnProfileAsync(olha, Arg.Any<CancellationToken>()).Returns((StudentProfileDto?)null);

        var faces = Substitute.For<IPersonAvatarClient>();
        faces.GetManyAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, string>());

        var services = new ServiceCollection();
        services.AddSingleton(bookings);
        services.AddSingleton(slots);
        services.AddSingleton(students);
        services.AddSingleton(faces);
        services.AddScoped<GetVenuelessClassRosterHandler>();

        return new Fixture
        {
            Client = new OwnClassRosterClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>()),
            Slot = slot,
            Teacher = teacher,
            Anna = anna,
        };
    }

    [Fact]
    public async Task TheOwner_ReadsTheBookedPeople_ByTheirOwnProfiles_InTheOrderTheyBooked()
    {
        var f = Setup();

        var view = await f.Client.GetAsync(f.Slot.Id.Value, f.Teacher, CancellationToken.None);

        Assert.NotNull(view);
        Assert.Equal(2, view!.Registered);
        Assert.Equal(10, view.Capacity);
        Assert.Contains(view.Rows, r => r.Name == "Анна Мороз");
        // A person with no profile name is drawn «учасник» by the view, never named by a guess here.
        Assert.Contains(view.Rows, r => r.Name.Length == 0);
    }

    // D52-X43a (#11577 layer 3) — «оплатили» and the sum count the payments the teacher marks: a marked seat of a priced class is a paid row worth the class's price.
    [Fact]
    public async Task AMarkedSeat_IsPaid_AndTheSumIsTheClassesPriceOnce()
    {
        var f = Setup(price: 35_000, markAnnaPaid: true);

        var view = (await f.Client.GetAsync(f.Slot.Id.Value, f.Teacher, CancellationToken.None))!;

        Assert.Equal(1, view.Paid);
        Assert.Equal(35_000, view.PaidKopecks);
        var anna = view.Rows.Single(r => r.Name == "Анна Мороз");
        Assert.Equal(FlowOS.Web.Components.Shared.BookingPaymentMark.Paid, anna.Payment);
        Assert.Equal(35_000, anna.PaidKopecks);
        Assert.Equal(FlowOS.Web.Components.Shared.BookingPaymentMark.None, view.Rows.Single(r => r.Name.Length == 0).Payment);
    }

    [Fact]
    public async Task APricedClassWithNothingMarked_CountsNobodyAndAZeroSum()
    {
        var f = Setup(price: 35_000);

        var view = (await f.Client.GetAsync(f.Slot.Id.Value, f.Teacher, CancellationToken.None))!;

        Assert.Equal(0, view.Paid);
        Assert.Equal(0, view.PaidKopecks);
    }

    // A free class carries no mark and no sum cell (#5622): a mark stored on its seat is not drawn.
    [Fact]
    public async Task AMarkOnAFreeClass_IsNotDrawn_AndThereIsNoSum()
    {
        var f = Setup(price: null, markAnnaPaid: true);

        var view = (await f.Client.GetAsync(f.Slot.Id.Value, f.Teacher, CancellationToken.None))!;

        Assert.Equal(0, view.Paid);
        Assert.Null(view.PaidKopecks);
        Assert.All(view.Rows, r => Assert.Equal(FlowOS.Web.Components.Shared.BookingPaymentMark.None, r.Payment));
    }

    [Fact]
    public async Task AnyoneElse_GetsNothing_NotEvenThatThereArePeople()
    {
        var f = Setup();

        Assert.Null(await f.Client.GetAsync(f.Slot.Id.Value, PlatformActorId.New(), CancellationToken.None));
        Assert.Null(await f.Client.GetAsync(f.Slot.Id.Value, f.Anna, CancellationToken.None));
    }

    [Fact]
    public async Task AClassThatHasAStudio_IsNotThisReads()
    {
        var f = Setup(slotHasStudio: true);

        Assert.Null(await f.Client.GetAsync(f.Slot.Id.Value, f.Teacher, CancellationToken.None));
    }

    [Fact]
    public async Task ACancelledBooking_HasLeft_AndAStudiosBookingIsNotListed()
    {
        var f = Setup(olhaCancelled: true, addAStudiosBooking: true);

        var view = await f.Client.GetAsync(f.Slot.Id.Value, f.Teacher, CancellationToken.None);

        var row = Assert.Single(view!.Rows);
        Assert.Equal("Анна Мороз", row.Name);
    }

    // What the class has no source for is not made up: no notes, no «вперше», no payment mark, no queue; the sum is 0 for a priced class and absent for a free one.
    [Theory]
    [InlineData(null, null)]
    [InlineData(30000L, 0L)]
    public async Task WhatHasNoSource_IsNotMadeUp_AndTheSumExistsOnlyForAPricedClass(long? price, long? expectedSum)
    {
        var f = Setup(price: price);

        var view = await f.Client.GetAsync(f.Slot.Id.Value, f.Teacher, CancellationToken.None);

        Assert.All(view!.Rows, r =>
        {
            Assert.Null(r.Note);
            Assert.False(r.FirstTime);
            Assert.Equal(BookingPaymentMark.None, r.Payment);
        });
        Assert.Equal(0, view.Queued);
        Assert.Equal(0, view.Paid);
        Assert.Equal(expectedSum, view.PaidKopecks);
    }
}
