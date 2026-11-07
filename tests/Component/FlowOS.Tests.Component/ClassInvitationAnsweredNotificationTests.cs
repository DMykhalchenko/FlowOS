using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Notifications;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// DEC-394 (#9279, board InboxInviteDeclined) — the teacher's «Події»: a declined invitation and one that lapsed unanswered are two quiet in-app rows addressed to the teacher, a person,
// under the platform tenant; a redelivery is not an error.
public sealed class ClassInvitationAnsweredNotificationTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = Now.AddDays(5);
    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly PlatformActorId _student = PlatformActorId.New();
    private readonly List<NotificationRequest> _sent = [];

    private ScheduleSlot Slot()
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(TenantId.New(), "Вечірня віньяса", new TimeRange(Start, Start.AddHours(1)), 10, "yoga", HallId.New());
        slot.OpenBooking();
        return slot;
    }

    private (RequestNotificationHandler Request, IStudentProfileRepository Students, IScheduleSlotRepository Slots) Build(ScheduleSlot slot, bool duplicate = false)
    {
        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                _sent.Add(ci.ArgAt<NotificationRequest>(0));
                return Task.FromResult(!duplicate);
            });

        var request = new RequestNotificationHandler(
            notifications, Substitute.For<INotificationPreferenceRepository>(), Substitute.For<IPlatformNotificationPreferenceRepository>(), Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(), Substitute.For<ITenantNotificationDefaultsRepository>(), TimeProvider.System);

        var students = Substitute.For<IStudentProfileRepository>();
        students.FindByActorAsync(_student, Arg.Any<CancellationToken>()).Returns(StudentProfile.Provision(_student, "Марія Бондар"));
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);
        return (request, students, slots);
    }

    private static StudioTime Time() => new(new ConfigurationBuilder().Build());

    [Fact]
    public async Task ADeclinedInvitation_IsOneQuietInAppRowForTheTeacher_NamingTheStudentAndTheClass()
    {
        var slot = Slot();
        var (request, students, slots) = Build(slot);
        var handler = new BookingInvitationDeclinedNotificationHandler(request, students, slots, Time(), NullLogger<BookingInvitationDeclinedNotificationHandler>.Instance);
        var booking = BookingId.New();
        var domainEvent = new BookingInvitationDeclined(null, booking, new SlotId(slot.Id.Value), _student, _teacher, Now);

        await handler.HandleAsync(OutboxMessage.For(null, typeof(BookingInvitationDeclined).FullName!, JsonSerializer.Serialize(domainEvent), Now), CancellationToken.None);

        var row = Assert.Single(_sent);
        Assert.Equal("booking.invitation_declined", row.TemplateKey);
        Assert.Equal(NotificationChannel.InApp, row.Channel);
        Assert.Equal(RecipientRef.ForActor(_teacher.Value).ToString(), row.RecipientRef);
        Assert.Equal(booking.Value.ToString(), row.CorrelationKey);
        Assert.Equal("Марія Б.", row.Parameters["Name"]);
        Assert.Equal("Вечірня віньяса", row.Parameters["ClassName"]);
        Assert.Equal($"/practitioner/students/{_student.Value}", row.Parameters[NotificationParameterKeys.TargetRoute]);
    }

    [Fact]
    public async Task ALapsedInvitation_IsItsOwnRow()
    {
        var slot = Slot();
        var (request, students, slots) = Build(slot);
        var handler = new BookingInvitationExpiredNotificationHandler(request, students, slots, Time(), NullLogger<BookingInvitationExpiredNotificationHandler>.Instance);
        var domainEvent = new BookingInvitationExpired(null, BookingId.New(), new SlotId(slot.Id.Value), _student, _teacher, Now);

        await handler.HandleAsync(OutboxMessage.For(null, typeof(BookingInvitationExpired).FullName!, JsonSerializer.Serialize(domainEvent), Now), CancellationToken.None);

        Assert.Equal("booking.invitation_expired", Assert.Single(_sent).TemplateKey);
    }

    [Fact]
    public async Task ARedelivery_IsNotAnError()
    {
        var slot = Slot();
        var (request, students, slots) = Build(slot, duplicate: true);
        var handler = new BookingInvitationDeclinedNotificationHandler(request, students, slots, Time(), NullLogger<BookingInvitationDeclinedNotificationHandler>.Instance);
        var domainEvent = new BookingInvitationDeclined(null, BookingId.New(), new SlotId(slot.Id.Value), _student, _teacher, Now);

        await handler.HandleAsync(OutboxMessage.For(null, typeof(BookingInvitationDeclined).FullName!, JsonSerializer.Serialize(domainEvent), Now), CancellationToken.None);

        Assert.Single(_sent);
    }
}
