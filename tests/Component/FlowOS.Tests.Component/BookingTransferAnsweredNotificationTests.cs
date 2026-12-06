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

// D52-X69 item 5 (#12188) — the space that proposed to move a person is told once: when the person kept the booking and when they did not answer. Two quiet in-app rows addressed to the host who
// proposed, a person, under the platform tenant, keyed by the proposal; a redelivery is not an error; a proposal that was merely made or withdrawn tells nobody.
public sealed class BookingTransferAnsweredNotificationTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = Now.AddDays(5);
    private readonly PlatformActorId _host = PlatformActorId.New();
    private readonly PlatformActorId _person = PlatformActorId.New();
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
            notifications, ExplicitEmailOptIn.Preferences(), ExplicitEmailOptIn.PlatformPreferences(), Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(), Substitute.For<ITenantNotificationDefaultsRepository>(), TimeProvider.System);

        var students = Substitute.For<IStudentProfileRepository>();
        students.FindByActorAsync(_person, Arg.Any<CancellationToken>()).Returns(StudentProfile.Provision(_person, "Марія Бондар"));
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);
        return (request, students, slots);
    }

    private static StudioTime Time() => new(new ConfigurationBuilder().Build());

    [Fact]
    public async Task AKeptBooking_IsOneQuietInAppRowForTheHost_NamingThePersonAndTheNewClass()
    {
        var slot = Slot();
        var (request, students, slots) = Build(slot);
        var handler = new BookingTransferDeclinedNotificationHandler(request, students, slots, Time(), NullLogger<BookingTransferDeclinedNotificationHandler>.Instance);
        var booking = BookingId.New();
        var domainEvent = new BookingTransferDeclined(null, booking, new SlotId(slot.Id.Value), BookingId.New(), BookingSubject.OfActor(_person), _person, _host, Now);

        await handler.HandleAsync(OutboxMessage.For(null, typeof(BookingTransferDeclined).FullName!, JsonSerializer.Serialize(domainEvent), Now), CancellationToken.None);

        var row = Assert.Single(_sent);
        Assert.Equal("booking.transfer_declined", row.TemplateKey);
        Assert.Equal(NotificationChannel.InApp, row.Channel);
        Assert.Equal(RecipientRef.ForActor(_host.Value).ToString(), row.RecipientRef);
        Assert.Equal(booking.Value.ToString(), row.CorrelationKey);
        Assert.Equal("Марія Б.", row.Parameters["Name"]);
        Assert.Equal("Вечірня віньяса", row.Parameters["ClassName"]);
        Assert.Equal($"/me/event/{slot.Id.Value}", row.Parameters[NotificationParameterKeys.TargetRoute]);
    }

    [Fact]
    public async Task AnUnansweredProposal_IsItsOwnRow()
    {
        var slot = Slot();
        var (request, students, slots) = Build(slot);
        var handler = new BookingTransferExpiredNotificationHandler(request, students, slots, Time(), NullLogger<BookingTransferExpiredNotificationHandler>.Instance);
        var domainEvent = new BookingTransferExpired(null, BookingId.New(), new SlotId(slot.Id.Value), BookingId.New(), BookingSubject.OfActor(_person), _person, _host, Now);

        await handler.HandleAsync(OutboxMessage.For(null, typeof(BookingTransferExpired).FullName!, JsonSerializer.Serialize(domainEvent), Now), CancellationToken.None);

        Assert.Equal("booking.transfer_expired", Assert.Single(_sent).TemplateKey);
    }

    [Fact]
    public async Task ARedelivery_IsNotAnError()
    {
        var slot = Slot();
        var (request, students, slots) = Build(slot, duplicate: true);
        var handler = new BookingTransferDeclinedNotificationHandler(request, students, slots, Time(), NullLogger<BookingTransferDeclinedNotificationHandler>.Instance);
        var domainEvent = new BookingTransferDeclined(null, BookingId.New(), new SlotId(slot.Id.Value), BookingId.New(), BookingSubject.OfActor(_person), _person, _host, Now);

        await handler.HandleAsync(OutboxMessage.For(null, typeof(BookingTransferDeclined).FullName!, JsonSerializer.Serialize(domainEvent), Now), CancellationToken.None);

        Assert.Single(_sent);
    }
}
