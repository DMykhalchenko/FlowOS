// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Memberships;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using AttendanceClientId = FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId;
using AttendanceSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;
using Booking = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using IActOccurrenceRepository = FlowOS.Modules.Attendance.Application.Queries.IActOccurrenceRepository;
using IBookingRepository = FlowOS.Modules.Booking.Application.Queries.IBookingRepository;

namespace FlowOS.Tests.Component;

// #9907 — the two groups of the membership sheet (D52-M6): the real client over the real event-detail handler, the stores as doubles.
public sealed class MembershipUsageClientTests
{
    private static readonly DateTimeOffset Now = new(2030, 1, 10, 12, 0, 0, TimeSpan.Zero);

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class Harness
    {
        public TenantId Tenant { get; } = TenantId.New();
        public Membership Membership { get; }
        public IMembershipRepository Memberships { get; } = Substitute.For<IMembershipRepository>();
        public IBookingRepository Bookings { get; } = Substitute.For<IBookingRepository>();
        public IActOccurrenceRepository Occurrences { get; } = Substitute.For<IActOccurrenceRepository>();
        public IScheduleSlotRepository Slots { get; } = Substitute.For<IScheduleSlotRepository>();
        public IStudioInstructorRepository Instructors { get; } = Substitute.For<IStudioInstructorRepository>();
        public IHallRepository Halls { get; } = Substitute.For<IHallRepository>();

        public Harness()
        {
            Membership = Membership.Create(Tenant, new MembershipClientId(Guid.NewGuid()), "Абонемент · 8 занять", 8, Now.AddDays(-60), Now.AddDays(60));
            Memberships.FindAsync(Arg.Any<MembershipId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(call => call.ArgAt<TenantId>(1) == Tenant && call.ArgAt<MembershipId>(0) == Membership.Id ? Membership : null);
            Bookings.GetByIdsAsync(Arg.Any<IReadOnlyCollection<BookingId>>(), Arg.Any<CancellationToken>()).Returns([]);
            Bookings.GetByMembershipAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([]);
        }

        public ScheduleSlot Slot(string title, DateTimeOffset start)
        {
            var slot = ScheduleSlot.CreateHistoricalFixture(Tenant, title, new TimeRange(start, start.AddHours(1)), 10, "Yoga", HallId.New());
            Slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);
            return slot;
        }

        public Guid Attended(ScheduleSlot slot)
        {
            var host = TrustSubjectRef.From(PlatformActorId.New());
            var occurrence = ActOccurrence.OpenOnSchedule(Tenant, new AttendanceSlotId(slot.Id.Value), host, slot.TimeRange!.Value.EndUtc);
            var student = TrustSubjectRef.From(Tenant, new AttendanceClientId(Guid.NewGuid()));
            occurrence.RecordStudentPresent(student, host, CommitKind.Booked);
            var partId = occurrence.Parts.Single(p => p.Subject == student).Id;
            Occurrences.FindByPartAsync(partId, Tenant, Arg.Any<CancellationToken>()).Returns(occurrence);
            Membership.TryConsumeVisit(partId.Value, Guid.NewGuid(), DateOnly.FromDateTime(Now.UtcDateTime), Now);
            return partId.Value;
        }

        public MembershipUsageClient Client(TenantId? asked = null)
        {
            var services = new ServiceCollection();
            services.AddSingleton(Memberships);
            services.AddSingleton(Bookings);
            services.AddSingleton(Occurrences);
            services.AddSingleton(Slots);
            services.AddSingleton(Instructors);
            services.AddSingleton(Halls);
            services.AddScoped<GetEventDetailHandler>();
            return new MembershipUsageClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), new Clock(Now));
        }
    }

    [Fact]
    public async Task AnAttendedClass_IsInTheUsedGroup_NewestFirst_AndTheTotalIsTakenPlusLeft()
    {
        var h = new Harness();
        h.Attended(h.Slot("Хатха", Now.AddDays(-8)));
        h.Attended(h.Slot("Віньяса", Now.AddDays(-1)));

        var usage = await h.Client().GetAsync(h.Tenant, h.Membership.Id.Value, CancellationToken.None);

        Assert.NotNull(usage);
        Assert.Equal(["Віньяса", "Хатха"], usage.Used.Select(r => r.Title));
        Assert.All(usage.Used, r => Assert.Equal(MembershipUsageState.Attended, r.State));
        Assert.Empty(usage.Planned);
        Assert.Equal(8, usage.Total);
    }

    [Fact]
    public async Task AConfirmedBookingOfAClassNotYetHeld_IsPlanned_AndAPastOneIsNot()
    {
        var h = new Harness();
        var future = h.Slot("Хатха", Now.AddDays(2));
        var past = h.Slot("Віньяса", Now.AddDays(-2));
        Booking Confirmed(ScheduleSlot s)
        {
            var b = Booking.Create(h.Tenant, new BookingClientId(Guid.NewGuid()), new BookingSlotId(s.Id.Value), false, false, true, s.TimeRange!.Value.StartUtc, Now.AddDays(-30), membershipId: h.Membership.Id.Value);
            b.Confirm(5, false, Now.AddDays(-30));
            return b;
        }

        h.Bookings.GetByMembershipAsync(h.Tenant, h.Membership.Id.Value, Arg.Any<CancellationToken>()).Returns([Confirmed(future), Confirmed(past)]);

        var usage = await h.Client().GetAsync(h.Tenant, h.Membership.Id.Value, CancellationToken.None);

        Assert.Equal(["Хатха"], usage!.Planned.Select(r => r.Title));
        Assert.Empty(usage.Used);
    }

    [Fact]
    public async Task ALateCancelThatWasCharged_IsUsed_AsMissed()
    {
        var h = new Harness();
        var slot = h.Slot("Віньяса", Now.AddDays(-3));
        var booking = Booking.Create(h.Tenant, new BookingClientId(Guid.NewGuid()), new BookingSlotId(slot.Id.Value), false, false, true, slot.TimeRange!.Value.StartUtc, Now.AddDays(-30), membershipId: h.Membership.Id.Value);
        h.Bookings.GetByIdsAsync(Arg.Any<IReadOnlyCollection<BookingId>>(), Arg.Any<CancellationToken>()).Returns([booking]);
        h.Membership.TryConsumeVisit(booking.Id.Value, booking.Id.Value, DateOnly.FromDateTime(Now.UtcDateTime), Now);

        var usage = await h.Client().GetAsync(h.Tenant, h.Membership.Id.Value, CancellationToken.None);

        var row = Assert.Single(usage!.Used);
        Assert.Equal(MembershipUsageState.MissedCharged, row.State);
        Assert.Equal("Віньяса", row.Title);
    }

    [Fact]
    public async Task AnotherStudio_ReadsNothing()
    {
        var h = new Harness();
        h.Attended(h.Slot("Хатха", Now.AddDays(-1)));

        var usage = await h.Client().GetAsync(TenantId.New(), h.Membership.Id.Value, CancellationToken.None);

        Assert.Null(usage);
    }

    [Fact]
    public async Task AnUnlimitedMembership_HasNoTotal()
    {
        var h = new Harness();
        var unlimited = Membership.Create(h.Tenant, new MembershipClientId(Guid.NewGuid()), "Безліміт", 0, Now.AddDays(-5), Now.AddDays(25), isUnlimited: true);
        h.Memberships.FindAsync(unlimited.Id, h.Tenant, Arg.Any<CancellationToken>()).Returns(unlimited);

        var usage = await h.Client().GetAsync(h.Tenant, unlimited.Id.Value, CancellationToken.None);

        Assert.Null(usage!.Total);
    }
}
