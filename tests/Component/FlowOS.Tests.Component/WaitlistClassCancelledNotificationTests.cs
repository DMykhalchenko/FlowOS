using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Notifications;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #7786 (D50-S2) — the people still in the queue of a cancelled class are told quietly in the app: one in-app row each, keyed by the entry, nothing for a person who left the queue themselves.
public sealed class WaitlistClassCancelledNotificationTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = Now.AddDays(5);
    private readonly TenantId _tenant = TenantId.New();
    private readonly List<NotificationRequest> _sent = [];

    private WaitlistClassCancelledNotificationHandler Build(ScheduleSlot slot, bool duplicate = false)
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

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindAsync(slot.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(slot);
        return new WaitlistClassCancelledNotificationHandler(
            request, slots, Substitute.For<IClientRepository>(), new StudioTime(new ConfigurationBuilder().Build()), NullLogger<WaitlistClassCancelledNotificationHandler>.Instance);
    }

    private ScheduleSlot Slot() =>
        ScheduleSlot.CreateHistoricalFixture(_tenant, "Вечірня віньяса", new TimeRange(Start, Start.AddHours(1)), 10, "yoga", HallId.New());

    private OutboxMessage Message(ScheduleSlot slot, PlatformActorId person, string reason)
    {
        var removed = new WaitlistEntryRemoved(
            _tenant, WaitlistEntryId.New(), new ClientId(person.Value), new SlotId(slot.Id.Value), reason, Now, BookingSubjectKind.PlatformActor);
        return OutboxMessage.For(_tenant, typeof(WaitlistEntryRemoved).FullName!, JsonSerializer.Serialize(removed), Now);
    }

    [Fact]
    public async Task APersonInTheQueueOfACancelledClass_GetsOneQuietInAppRow()
    {
        var slot = Slot();
        var person = PlatformActorId.New();
        var message = Message(slot, person, BookingCancellationReasons.ClassCancelled);

        await Build(slot).HandleAsync(message, CancellationToken.None);

        var row = Assert.Single(_sent);
        Assert.Equal("booking.waitlist_class_cancelled", row.TemplateKey);
        Assert.Equal(NotificationChannel.InApp, row.Channel);
        Assert.Equal(RecipientRef.ForActor(person.Value).ToString(), row.RecipientRef);
        Assert.Equal("Вечірня віньяса", row.Parameters["ClassName"]);
    }

    [Fact]
    public async Task APersonWhoLeftTheQueueThemselves_IsNotTold()
    {
        var slot = Slot();
        var message = Message(slot, PlatformActorId.New(), "client_request");

        await Build(slot).HandleAsync(message, CancellationToken.None);

        Assert.Empty(_sent);
    }

    [Fact]
    public async Task ARedelivery_IsNotAnError()
    {
        var slot = Slot();
        var message = Message(slot, PlatformActorId.New(), BookingCancellationReasons.ClassCancelled);

        await Build(slot, duplicate: true).HandleAsync(message, CancellationToken.None);

        Assert.Single(_sent);
    }
}
