using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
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

    private readonly List<NotificationRequest> _all = [];

    // The in-app notices only: the push is a second request of the same template, asserted by the tests that name it.
    private IEnumerable<NotificationRequest> _sent => _all.Where(row => row.Channel == NotificationChannel.InApp);
    private readonly List<ActionItem> _items = [];

    // The push asks PushEventCatalog.Urgency against the clock: a class is pushed only within 24 h of its start, and the class here is in 2100.
    private sealed class ClockAt(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private LowAttendanceWarningSweeper Build(ScheduleSlot slot, int booked, bool flagOn = true, bool duplicate = false, bool device = true, int? spaceHours = null, PlatformActorId? leader = null, StudioInstructor? instructor = null)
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
                _all.Add(call.ArgAt<NotificationRequest>(0));
                return Task.FromResult(!duplicate);
            });
        var request = new RequestNotificationHandler(
            notifications, ExplicitEmailOptIn.Preferences(), ExplicitEmailOptIn.PlatformPreferences(), Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(), Substitute.For<ITenantNotificationDefaultsRepository>(), TimeProvider.System);

        var subscriptions = Substitute.For<IPushSubscriptionRepository>();
        subscriptions.GetByActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(call =>
            Task.FromResult<IReadOnlyList<PushSubscription>>(device ? [PushSubscription.Register(call.ArgAt<PlatformActorId>(0), "https://push.example.net/a", "key", "auth", "phone", Start)] : []));
        var actionItems = Substitute.For<IActionItemRepository>();
        actionItems.TryAddAsync(Arg.Any<ActionItem>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            _items.Add(call.ArgAt<ActionItem>(0));
            return Task.FromResult(true);
        });

        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var space = Tenant.Create(call.ArgAt<TenantId>(0), "Studio", "studio");
            if (spaceHours is { } hours)
                space.SetLowAttendanceWarningHours(hours);
            return Task.FromResult<Tenant?>(space);
        });

        var flags = Substitute.For<IReleaseFlagGate>();
        flags.IsEnabled(ReleaseFlags.SchedulingMinBookingsCancel).Returns(flagOn);

        return new LowAttendanceWarningSweeper(
            slots, count, new BookingHostRecipientResolver(slots, instructors, hosts), hosts, request,
            new HostPushRequester(request, subscriptions, new ClockAt(Start.AddHours(-5)), NullLogger<HostPushRequester>.Instance), new CreateActionItemHandler(actionItems), tenants,
            new StudioTime(new ConfigurationBuilder().Build()), flags, NullLogger<LowAttendanceWarningSweeper>.Instance);
    }

    private static ScheduleSlot AClass(int? minimum, StudioInstructor? instructor = null)
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Вечірня віньяса", new TimeRange(Start, Start.AddHours(1)), capacity: 12, discipline: "yoga", HallId.New(), instructor?.Id);
        slot.OpenBooking();
        if (minimum is { } min)
            slot.ApplyLowAttendanceRule(null, min);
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
        slot.ApplyLowAttendanceRule(null, 4);
        var sweeper = Build(slot, booked: 1, leader: hallOwner);

        await sweeper.SweepAsync(Start.AddHours(-5), CancellationToken.None);

        var row = Assert.Single(_sent);
        Assert.Equal(RecipientRef.ForActor(renter.Value).ToString(), row.RecipientRef);
    }

    [Fact]
    public async Task ThePersonWarned_GetsAPush_AndARowOfNeedsAction_ForTheClass()
    {
        var host = PlatformActorId.New();
        var slot = AClass(minimum: 4);
        var sweeper = Build(slot, booked: 2, leader: host);

        await sweeper.SweepAsync(Start.AddHours(-5), CancellationToken.None);

        var push = Assert.Single(_all, row => row.Channel == NotificationChannel.WebPush);
        Assert.Equal(RecipientRef.ForActor(host.Value).ToString(), push.RecipientRef);
        Assert.Equal(slot.Id.Value.ToString(), push.CorrelationKey);
        Assert.DoesNotContain(NotificationParameterKeys.SubjectClientId, push.Parameters.Keys);
        var item = Assert.Single(_items);
        Assert.Equal(ActionItemType.LowAttendance, item.Type);
        Assert.Equal(ActionItemSubjectKind.Slot, item.SubjectKind);
        Assert.Equal(slot.Id.Value, item.SubjectId);
        Assert.Equal(ActionItemRecipient.ForSpace(slot.TenantId!.Value).Value, item.RecipientRef);
        Assert.Equal(slot.ScheduledRange.StartUtc, item.DeadlineUtc);
    }

    [Fact]
    public async Task TheSpacesPeople_ShareOneRowAddressedToTheSpace_AndTheLeaderKeepsHisOwn()
    {
        var host = PlatformActorId.New();
        var teacher = PlatformActorId.New();
        var instructor = StudioInstructor.Create(TenantId.New(), "Марія");
        instructor.LinkActor(teacher);
        var slot = AClass(minimum: 4, instructor);
        slot.SetConfidentialByDefault(true);
        var sweeper = Build(slot, booked: 1, leader: host, instructor: instructor);

        await sweeper.SweepAsync(Start.AddHours(-5), CancellationToken.None);

        Assert.Equal(2, _items.Count);
        Assert.Single(_items, item => item.RecipientRef == RecipientRef.ForActor(teacher.Value).ToString());
        var spaceRow = Assert.Single(_items, item => item.RecipientRef != RecipientRef.ForActor(teacher.Value).ToString());
        Assert.Equal(ActionItemRecipient.ForSpace(slot.TenantId!.Value).Value, spaceRow.RecipientRef);
    }

    [Fact]
    public async Task ARepeatedSweep_AsksTheItemStoreAgain_SoASweepThatStoppedHalfwayFinishes()
    {
        var slot = AClass(minimum: 4);
        var sweeper = Build(slot, booked: 2, leader: PlatformActorId.New());

        await sweeper.SweepAsync(Start.AddHours(-5), CancellationToken.None);
        await sweeper.SweepAsync(Start.AddHours(-4), CancellationToken.None);

        Assert.Equal(2, _items.Count);
        Assert.All(_items, item => Assert.Equal(slot.Id.Value, item.SubjectId));
    }

    [Fact]
    public async Task APersonWithNoDevice_StillGetsTheRowAndTheInAppNotice_ButNoPush()
    {
        var sweeper = Build(AClass(minimum: 4), booked: 2, device: false, leader: PlatformActorId.New());

        await sweeper.SweepAsync(Start.AddHours(-5), CancellationToken.None);

        Assert.DoesNotContain(_all, row => row.Channel == NotificationChannel.WebPush);
        Assert.NotEmpty(_sent);
        Assert.Single(_items);
    }

    [Theory]
    [InlineData(12, 10, 1)]
    [InlineData(12, 13, 0)]
    [InlineData(3, 5, 0)]
    [InlineData(3, 2, 1)]
    [InlineData(24, 20, 1)]
    [InlineData(null, 5, 1)]
    [InlineData(null, 7, 0)]
    public async Task TheSpacesOwnHours_DecideWhenItsClassIsWarned(int? spaceHours, int hoursBefore, int warned)
    {
        var sweeper = Build(AClass(minimum: 4), booked: 1, spaceHours: spaceHours, leader: PlatformActorId.New());

        Assert.Equal(warned, await sweeper.SweepAsync(Start.AddHours(-hoursBefore), CancellationToken.None));
    }

    [Fact]
    public async Task AClassWithNoMinimum_IsNeverWarned()
    {
        var sweeper = Build(AClass(minimum: null), booked: 0, leader: PlatformActorId.New());

        Assert.Equal(0, await sweeper.SweepAsync(Start.AddHours(-5), CancellationToken.None));
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task AClassWithTheCancelRule_IsNeverWarned_ItHasOneOfTheTwo()
    {
        var slot = AClass(minimum: null);
        slot.ApplyLowAttendanceRule(new MinBookingsRule(4, 3), null);
        var sweeper = Build(slot, booked: 0, leader: PlatformActorId.New());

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
