using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #11302 — found on staging: a class cancelled by the «мало записів» rule left no notification request at all. The notice went by e-mail only, an e-mail that is not
// mandatory is off until the person switches it on (DEC-336), and the refusal was swallowed as a domain error. These tests run the real RequestNotificationHandler with a person
// who has chosen nothing — the situation of the demo host — and read what reaches the repository.
public sealed class MinBookingsCancelledNotificationHandlerTests
{
    // ScheduleSlot.Create reads the real clock, so the class is built far ahead; every other instant is an offset of this one anchor.
    private static readonly DateTimeOffset Anchor = new(2100, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeRange AFutureRange = new(Anchor, Anchor.AddHours(1));

    private sealed record Built(MinBookingsCancelledNotificationHandler Handler, List<(NotificationChannel Channel, string RecipientRef, IReadOnlyDictionary<string, string> Parameters)> Added);

    private static Built Build(ScheduleSlot slot, StudioInstructor? instructor, bool emailSwitchedOn)
    {
        var added = new List<(NotificationChannel, string, IReadOnlyDictionary<string, string>)>();

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<ScheduleSlot?>(slot));

        var instructors = Substitute.For<IStudioInstructorRepository>();
        instructors.FindAsync(Arg.Any<StudioInstructorId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(instructor));

        var hosts = Substitute.For<ITenantHostResolver>();
        hosts.ResolveHostActorAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<PlatformActorId?>(null));

        var notifications = Substitute.For<INotificationRepository>();
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var request = call.ArgAt<NotificationRequest>(0);
                added.Add((request.Channel, request.RecipientRef, request.Parameters));
                return Task.FromResult(true);
            });

        var request = new RequestNotificationHandler(
            notifications,
            emailSwitchedOn ? ExplicitEmailOptIn.Preferences() : Substitute.For<INotificationPreferenceRepository>(),
            emailSwitchedOn ? ExplicitEmailOptIn.PlatformPreferences() : Substitute.For<IPlatformNotificationPreferenceRepository>(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        var handler = new MinBookingsCancelledNotificationHandler(
            new BookingHostRecipientResolver(slots, instructors, hosts),
            hosts,
            request,
            slots,
            NullLogger<MinBookingsCancelledNotificationHandler>.Instance);

        return new Built(handler, added);
    }

    private static OutboxMessage ACancelMessage(TenantId tenantId, ScheduleSlotId slotId, string reason = ScheduleSlot.MinBookingsCancelReason) =>
        OutboxMessage.For(
            tenantId,
            typeof(ClassCancelled).FullName!,
            JsonSerializer.Serialize(new ClassCancelled(tenantId, slotId, Anchor.AddHours(-1), reason, WasBookingOpen: true, BookedCount: 0, MinBookings: 1)),
            Anchor.AddHours(-1));

    private static (ScheduleSlot Slot, StudioInstructor Instructor, PlatformActorId Actor) ALinkedClass(TenantId tenantId)
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(tenantId, "Instructor Name");
        instructor.LinkActor(actor);
        var slot = ScheduleSlot.Create(tenantId, "Тест автоотмены", AFutureRange, capacity: 10, discipline: "yoga", HallId.New(), instructor.Id);
        return (slot, instructor, actor);
    }

    [Fact]
    public async Task APersonWhoHasChosenNothing_StillGetsTheInAppNotice_NotJustAnEmailThatIsOffByDefault()
    {
        var tenantId = TenantId.New();
        var (slot, instructor, actor) = ALinkedClass(tenantId);
        var built = Build(slot, instructor, emailSwitchedOn: false);

        await built.Handler.HandleAsync(ACancelMessage(tenantId, slot.Id), CancellationToken.None);

        var notice = Assert.Single(built.Added);
        Assert.Equal(NotificationChannel.InApp, notice.Channel);
        Assert.Equal($"actor:{actor.Value}", notice.RecipientRef);
        Assert.Equal("Тест автоотмены", notice.Parameters["ClassName"]);
        Assert.Equal("0", notice.Parameters["Booked"]);
        Assert.Equal("1", notice.Parameters["Min"]);
    }

    [Fact]
    public async Task APersonWhoSwitchedEmailOn_GetsBothTheInAppNoticeAndTheEmail()
    {
        var tenantId = TenantId.New();
        var (slot, instructor, _) = ALinkedClass(tenantId);
        var built = Build(slot, instructor, emailSwitchedOn: true);

        await built.Handler.HandleAsync(ACancelMessage(tenantId, slot.Id), CancellationToken.None);

        Assert.Equal([NotificationChannel.InApp, NotificationChannel.Email], built.Added.Select(a => a.Channel).ToArray());
    }

    [Fact]
    public async Task AClassCancelledByHand_NeedsNoNoticeToThePersonWhoDidIt()
    {
        var tenantId = TenantId.New();
        var (slot, instructor, _) = ALinkedClass(tenantId);
        var built = Build(slot, instructor, emailSwitchedOn: true);

        await built.Handler.HandleAsync(ACancelMessage(tenantId, slot.Id, reason: "host_request"), CancellationToken.None);

        Assert.Empty(built.Added);
    }
}
