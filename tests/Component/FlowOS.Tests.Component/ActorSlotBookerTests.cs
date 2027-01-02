// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Web.Booking;
using FlowOS.Web.Memberships;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Component;

// #7480 / DEC-276 — the door asks the OWNER of the slot, not whether it has a tenant. A practitioner's class in a studio's hall is
// booked as the student's actor under the hall's tenant (no studio Client) once Release.Booking.RouteByOwner is on, and refused as
// before while it is off; a venue-less class is unchanged; a studio's own class is never this door's.
public sealed class ActorSlotBookerTests
{
    private static readonly TenantId Hall = TenantId.New();
    private static readonly DateTimeOffset Start = new(2030, 1, 7, 10, 0, 0, TimeSpan.Zero);

    private sealed class Booked
    {
        public List<BookingAggregate> Stored { get; } = [];
    }

    private static (ActorSlotBooker Booker, Booked Booked) Booker(bool flagOn, TeacherAbonementForBooking? teacherAbonement = null)
    {
        var booked = new Booked();
        var repo = Substitute.For<IBookingRepository>();
        repo.ExecuteUnderSlotCapacityLockAsync(
                Arg.Any<SlotId>(), Arg.Any<Func<CancellationToken, Task<VenuelessBookingDto>>>(), Arg.Any<CancellationToken>())
            .Returns(ci => ci.Arg<Func<CancellationToken, Task<VenuelessBookingDto>>>()(ci.Arg<CancellationToken>()));
        repo.HasActiveBookingForSlotByActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<SlotId>(), Arg.Any<CancellationToken>())
            .Returns(false);
        repo.CountConfirmedForSlotsAsync(Arg.Any<IReadOnlyCollection<SlotId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<SlotId, int>>(new Dictionary<SlotId, int>()));
        repo.AddAsync(Arg.Do<BookingAggregate>(b => booked.Stored.Add(b)), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

        var flags = Substitute.For<IReleaseFlagGate>();
        flags.IsEnabled(ReleaseFlags.BookingRouteByOwner).Returns(flagOn);

        return (new ActorSlotBooker(
            new CreateVenuelessBookingHandler(repo, new FixedClock()),
            new CreateBookingForActorOnTenantSlotHandler(repo, new FixedClock()),
            flags, teacherAbonement), booked);
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2030, 1, 5, 9, 0, 0, TimeSpan.Zero);
    }

    private static ScheduleSlot Open(ScheduleSlot slot)
    {
        slot.OpenBooking(nowUtc: new DateTimeOffset(2030, 1, 5, 9, 0, 0, TimeSpan.Zero));
        return slot;
    }

    private static ScheduleSlot PractitionersClassInAHall() => Open(ScheduleSlot.CreateHistoricalFixture(
        Hall, "Hatha", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", HallId.New(), ownedBy: SlotOwner.Practitioner(PlatformActorId.New())));

    private static ScheduleSlot StudiosOwnClass() => Open(ScheduleSlot.CreateHistoricalFixture(
        Hall, "Hatha", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", HallId.New(), ownedBy: SlotOwner.Studio(Hall)));

    private static ScheduleSlot VenuelessClass() => Open(ScheduleSlot.CreateHistoricalFixture(
        null, "Hatha", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", null, ownedBy: SlotOwner.Practitioner(PlatformActorId.New())));

    private static TeacherAbonementForBooking AbonementLookup(params TeacherMembership[] held)
    {
        var repository = Substitute.For<ITeacherMembershipRepository>();
        repository.GetSoldToAsync(Arg.Any<PlatformActorId>(), Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns(ci => (IReadOnlyList<TeacherMembership>)held
                .Where(m => m.ActorId == ci.ArgAt<PlatformActorId>(0) && ci.ArgAt<IReadOnlyCollection<PlatformActorId>>(1).Contains(m.StudentId))
                .ToList());
        var services = new ServiceCollection().AddSingleton(repository).AddScoped<GetTeacherMembershipsForStudentsHandler>().BuildServiceProvider();
        return new TeacherAbonementForBooking(
            services.GetRequiredService<IServiceScopeFactory>(), new OnlyReleaseFlagGate(ReleaseFlags.MembershipsTeacherSales), new StudioTime(new ConfigurationBuilder().Build()));
    }

    // #12666 — a student who holds a valid abonement of the class's teacher books on it, on both actor routes.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ABookingOfTheTeachersClass_RecordsTheStudentsAbonement_OnBothActorRoutes(bool inAHall)
    {
        var slot = inAHall ? PractitionersClassInAHall() : VenuelessClass();
        var student = PlatformActorId.New();
        var abonement = TeacherMembershipPlan.Create(new PlatformActorId(slot.Owner.Id), "Пакет", 4, false, 30, 80000, Start.AddDays(-9))
            .Sell(student, DateOnly.FromDateTime(Start.UtcDateTime), Start.AddDays(-9));
        var (booker, booked) = Booker(flagOn: true, AbonementLookup(abonement));

        await booker.BookAsync(slot, student, BookingAuthor.Person, bookerIsSlotInstructor: false, default);

        var own = Assert.Single(booked.Stored, b => b.SubjectId == student.Value);
        Assert.Equal(abonement.Id.Value, own.TeacherMembershipId);
        Assert.Null(own.MembershipId);
    }

    [Fact]
    public void APractitionersClassInAHall_IsBookableOnlyWhileTheFlagIsOn()
    {
        var slot = PractitionersClassInAHall();

        Assert.False(Booker(flagOn: false).Booker.CanBook(slot));
        Assert.True(Booker(flagOn: true).Booker.CanBook(slot));
    }

    // #7673 (R1) — a confidential class never mints the studio a client, so its route cannot wait for the flag that moves ordinary hall classes onto the actor route.
    [Fact]
    public void AConfidentialPractitionersClassInAHall_IsBookedByTheActorRoute_WhateverTheFlagSays()
    {
        var slot = PractitionersClassInAHall();
        slot.SetConfidential(true, leaderOwnsTheData: true, hasBookings: false);

        Assert.True(Booker(flagOn: false).Booker.CanBook(slot));
        Assert.True(Booker(flagOn: false).Booker.IsActorRouteInHall(slot.Owner, slot.TenantId?.Value, confidential: true));
        Assert.False(Booker(flagOn: false).Booker.IsActorRouteInHall(slot.Owner, slot.TenantId?.Value, confidential: false));
    }

    [Fact]
    public void AStudiosOwnClass_IsNeverThisDoors_FlagOrNot()
    {
        Assert.False(Booker(flagOn: true).Booker.CanBook(StudiosOwnClass()));
        Assert.False(Booker(flagOn: false).Booker.CanBook(StudiosOwnClass()));
    }

    [Fact]
    public void AVenuelessClass_IsBookableWhetherOrNotTheFlagIsOn()
    {
        Assert.True(Booker(flagOn: false).Booker.CanBook(VenuelessClass()));
        Assert.True(Booker(flagOn: true).Booker.CanBook(VenuelessClass()));
    }

    // #7558 — a door that showed the consent line hands the editions in force to the booker, and both actor routes keep them on the booking.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ABookingWithConsent_RecordsItOnBothActorRoutes(bool inAHall)
    {
        var (booker, booked) = Booker(flagOn: true);
        var consent = new ConsentRecord(2, 1, Start.AddDays(-2), ConsentChannel.PublicPage);

        await booker.BookWithConsentAsync(inAHall ? PractitionersClassInAHall() : VenuelessClass(), PlatformActorId.New(), BookingAuthor.Person, bookerIsSlotInstructor: false, consent, attribution: null, lastTouch: null, CancellationToken.None);

        Assert.Equal(consent, Assert.Single(booked.Stored).Consent);
    }

    // #14115 — where the guest came from stays on the booking of a teacher's class, with a hall and without one.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ABookingWithConsent_KeepsBothTouchesOnBothActorRoutes(bool inAHall)
    {
        var (booker, booked) = Booker(flagOn: true);
        var first = AttributionInfo.Capture("link", "flowos", null, null, null, null);
        var last = AttributionInfo.Capture("instagram", "flowos", null, null, null, null);

        await booker.BookWithConsentAsync(inAHall ? PractitionersClassInAHall() : VenuelessClass(), PlatformActorId.New(), BookingAuthor.Person, bookerIsSlotInstructor: false, consent: null, first, last, CancellationToken.None);

        var stored = Assert.Single(booked.Stored);
        Assert.Equal(first, stored.Attribution);
        Assert.Equal(last, stored.LastTouch);
    }

    [Fact]
    public async Task ABookingWithoutConsent_RecordsNone()
    {
        var (booker, booked) = Booker(flagOn: true);

        await booker.BookAsync(VenuelessClass(), PlatformActorId.New(), BookingAuthor.Person, bookerIsSlotInstructor: false, CancellationToken.None);

        Assert.Null(Assert.Single(booked.Stored).Consent);
    }

    [Fact]
    public async Task ABookingOfAHallClass_IsTheStudentsActorUnderTheHallsTenant()
    {
        var (booker, booked) = Booker(flagOn: true);
        var actor = PlatformActorId.New();

        await booker.BookAsync(PractitionersClassInAHall(), actor, BookingAuthor.Person, bookerIsSlotInstructor: false, CancellationToken.None);

        var stored = Assert.Single(booked.Stored);
        Assert.Equal(BookingSubjectKind.PlatformActor, stored.SubjectKind);
        Assert.Equal(actor.Value, stored.SubjectId);
        Assert.Equal(Hall, stored.TenantIdOrNull);
    }

    [Fact]
    public async Task ABookingOfAVenuelessClass_HasNoTenant()
    {
        var (booker, booked) = Booker(flagOn: true);

        await booker.BookAsync(VenuelessClass(), PlatformActorId.New(), BookingAuthor.Person, bookerIsSlotInstructor: false, CancellationToken.None);

        Assert.Null(Assert.Single(booked.Stored).TenantIdOrNull);
    }
}
