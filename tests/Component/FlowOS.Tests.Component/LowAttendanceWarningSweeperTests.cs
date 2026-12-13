using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Notifications;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #7677 (D50-S4) — six hours before a class that is below its OWN minimum the leader is told, once; a class with no minimum, one that meets it, or one still further than six hours out is not.
public sealed class LowAttendanceWarningSweeperTests
{
    // ScheduleSlot.Create reads the real clock, so the class is built far ahead; every other instant is an offset of this one anchor.
    private static readonly DateTimeOffset Start = new(2100, 1, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly List<NotificationRequest> _sent = [];

    private LowAttendanceWarningSweeper Build(ScheduleSlot slot, int booked, bool flagOn = true, bool duplicate = false, PlatformActorId? leader = null, StudioInstructor? instructor = null)
    {
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetAllBookingOpenByDateRangeAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var from = call.ArgAt<DateTimeOffset>(0);
                var to = call.ArgAt<DateTimeOffset>(1);
                IReadOnlyList<ScheduleSlot> inRange = slot.ScheduledRange.StartUtc >= from && slot.ScheduledRange.StartUtc <= to ? [slot] : [];
                return Task.FromResult(inRange);
            });
        slots.FindAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<ScheduleSlot?>(slot));

        var count = Substitute.For<ISlotBookedCountReader>();
        count.CountAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult(booked));

        var instructors = Substitute.For<IStudioInstructorRepository>();
        instructors.FindAsync(Arg.Any<StudioInstructorId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(instructor));
        var hosts = Substitute.For<ITenantHostResolver>();
        hosts.ResolveHostActorAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<PlatformActorId?>(leader));

        var notifications = Substitute.For<INotificationRepository>();
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                _sent.Add(call.ArgAt<NotificationRequest>(0));
                return Task.FromResult(!duplicate);
            });
        var request = new RequestNotificationHandler(
            notifications, ExplicitEmailOptIn.Preferences(), ExplicitEmailOptIn.PlatformPreferences(), Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(), Substitute.For<ITenantNotificationDefaultsRepository>(), TimeProvider.System);

        var flags = Substitute.For<IReleaseFlagGate>();
        flags.IsEnabled(ReleaseFlags.SchedulingMinBookingsCancel).Returns(flagOn);

        return new LowAttendanceWarningSweeper(
            slots, count, new BookingHostRecipientResolver(slots, instructors, hosts), hosts, request,
            new StudioTime(new ConfigurationBuilder().Build()), flags, NullLogger<LowAttendanceWarningSweeper>.Instance);
    }

    private static ScheduleSlot AClass(int? minimum, StudioInstructor? instructor = null)
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Вечірня віньяса", new TimeRange(Start, Start.AddHours(1)), capacity: 12, discipline: "yoga", HallId.New(), instructor?.Id);
        slot.OpenBooking();
        if (minimum is { } min)
            slot.SetMinBookingsRule(new MinBookingsRule(min, 3));
        return slot;
    }

    [Fact]
    public async Task AClassBelowItsOwnMinimum_SixHoursBefore_WarnsTheHostOnceInTheApp()
    {
        var host = PlatformActorId.New();
        var slot = AClass(minimum: 4);
        var sweeper = Build(slot, booked: 2, leader: host);

        var warned = await sweeper.SweepAsync(Start.AddHours(-5), CancellationToken.None);

        Assert.Equal(1, warned);
        var row = Assert.Single(_sent);
        Assert.Equal("class.low_attendance", row.TemplateKey);
        Assert.Equal(NotificationChannel.InApp, row.Channel);
        Assert.Equal(RecipientRef.ForActor(host.Value).ToString(), row.RecipientRef);
        Assert.Equal(slot.Id.Value.ToString(), row.CorrelationKey);
        Assert.Equal("2", row.Parameters["Booked"]);
        Assert.Equal("12", row.Parameters["Capacity"]);
    }

    [Fact]
    public async Task AConfidentialClass_GivesTheSpaceANeutralRow_AndTheLeaderTheNumbers()
    {
        var host = PlatformActorId.New();
        var teacher = PlatformActorId.New();
        var instructor = StudioInstructor.Create(TenantId.New(), "Марія");
        instructor.LinkActor(teacher);
        var slot = AClass(minimum: 4, instructor);
        slot.SetConfidentialByDefault(true);
        var sweeper = Build(slot, booked: 1, leader: host, instructor: instructor);

        await sweeper.SweepAsync(Start.AddHours(-5), CancellationToken.None);

        var space = Assert.Single(_sent, row => row.RecipientRef == RecipientRef.ForActor(host.Value).ToString());
        Assert.DoesNotContain("ClassName", space.Parameters.Keys);
        Assert.DoesNotContain("Booked", space.Parameters.Keys);
        var leader = Assert.Single(_sent, row => row.RecipientRef == RecipientRef.ForActor(teacher.Value).ToString());
        Assert.Equal("1", leader.Parameters["Booked"]);
        Assert.Equal("Вечірня віньяса", leader.Parameters["ClassName"]);
    }

    [Fact]
    public async Task ARentedClass_WarnsOnlyItsOwner_NotTheOwnerOfTheHall()
    {
        var hallOwner = PlatformActorId.New();
        var renter = PlatformActorId.New();
        var slot = ScheduleSlot.Create(
            TenantId.New(), "Віньяса в оренді", new TimeRange(Start, Start.AddHours(1)), capacity: 12, discipline: "yoga", HallId.New(), ownedBy: SlotOwner.Practitioner(renter));
        slot.OpenBooking();
        slot.SetMinBookingsRule(new MinBookingsRule(4, 3));
        var sweeper = Build(slot, booked: 1, leader: hallOwner);

        await sweeper.SweepAsync(Start.AddHours(-5), CancellationToken.None);

        var row = Assert.Single(_sent);
        Assert.Equal(RecipientRef.ForActor(renter.Value).ToString(), row.RecipientRef);
    }

    [Fact]
    public async Task AClassWithNoMinimum_IsNeverWarned()
    {
        var sweeper = Build(AClass(minimum: null), booked: 0, leader: PlatformActorId.New());

        Assert.Equal(0, await sweeper.SweepAsync(Start.AddHours(-5), CancellationToken.None));
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task AClassThatMeetsItsMinimum_IsNotWarned()
    {
        var sweeper = Build(AClass(minimum: 4), booked: 4, leader: PlatformActorId.New());

        Assert.Equal(0, await sweeper.SweepAsync(Start.AddHours(-5), CancellationToken.None));
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task AClassMoreThanSixHoursOut_IsNotWarnedYet()
    {
        var sweeper = Build(AClass(minimum: 4), booked: 0, leader: PlatformActorId.New());

        Assert.Equal(0, await sweeper.SweepAsync(Start.AddHours(-7), CancellationToken.None));
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task ASecondSweep_AsksAgainAndIsRefusedAsADuplicate_SoNobodyIsWarnedTwice()
    {
        var sweeper = Build(AClass(minimum: 4), booked: 1, duplicate: true, leader: PlatformActorId.New());

        Assert.Equal(0, await sweeper.SweepAsync(Start.AddHours(-5), CancellationToken.None));
    }

    [Fact]
    public async Task WithTheFlagOff_NothingIsAsked()
    {
        var sweeper = Build(AClass(minimum: 4), booked: 0, flagOn: false, leader: PlatformActorId.New());

        Assert.Equal(0, await sweeper.SweepAsync(Start.AddHours(-5), CancellationToken.None));
        Assert.Empty(_sent);
    }
}
