// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Notifications;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #7427 / DEC-255 D21-S5 — the people booked into a class whose leader was replaced are told once «Веде X · замість Y»; a booking made after the change knew who leads,
// a cancelled one has nothing to be told about, and a redelivery is not an error.
public sealed class SlotLeaderReplacedNotificationHandlerTests
{
    private static readonly DateTimeOffset Start = new(2099, 6, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ChangedAt = new(2099, 5, 25, 9, 0, 0, TimeSpan.Zero);

    private readonly TenantId _studio = TenantId.New();
    private readonly StudioInstructor _maria = StudioInstructor.Create(TenantId.New(), "Марія Бондар");
    private readonly StudioInstructor _olena = StudioInstructor.Create(TenantId.New(), "Олена Коваль");

    private ScheduleSlot InHall()
    {
        var slot = ScheduleSlot.Create(_studio, "Хатха", new TimeRange(Start, Start.AddHours(1)), 10, "yoga", HallId.New());
        slot.OpenBooking();
        return slot;
    }

    private BookingAggregate Booked(ScheduleSlot slot, Client client, DateTimeOffset requestedAt, bool confirm = true, bool cancel = false)
    {
        var booking = BookingAggregate.Create(
            _studio, new BookingClientId(client.Id.Value), new BookingSlotId(slot.Id.Value),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: Start, nowUtc: requestedAt);
        if (confirm)
            booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        if (cancel)
            booking.Cancel(requestedAt.AddMinutes(1), Start, TimeSpan.Zero, "client_request");
        return booking;
    }

    private Client LinkedClient() => Client.CreateLinked(_studio, PlatformActorId.New(), $"{Guid.NewGuid():N}@example.test", "Ірина");

    private (SlotLeaderReplacedNotificationHandler Handler, List<(NotificationChannel Channel, string Recipient, string Template, string Correlation, IReadOnlyDictionary<string, string> Parameters)> Sent, IBookingRepository Bookings)
        Build(ScheduleSlot slot, IReadOnlyList<BookingAggregate> bookings, IReadOnlyList<Client> clients, bool duplicate = false, bool device = false)
    {
        var sent = new List<(NotificationChannel, string, string, string, IReadOnlyDictionary<string, string>)>();

        var bookingRepo = Substitute.For<IBookingRepository>();
        bookingRepo.GetBySlotAsync(_studio, Arg.Any<BookingSlotId>(), Arg.Any<CancellationToken>()).Returns(bookings);
        bookingRepo.GetBySlotAsync(Arg.Is<TenantId>(t => t != _studio), Arg.Any<BookingSlotId>(), Arg.Any<CancellationToken>()).Returns([]);

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindAsync(slot.Id, _studio, Arg.Any<CancellationToken>()).Returns(slot);

        var instructors = Substitute.For<IStudioInstructorRepository>();
        instructors.FindAsync(_maria.Id, _studio, Arg.Any<CancellationToken>()).Returns(_maria);
        instructors.FindAsync(_olena.Id, _studio, Arg.Any<CancellationToken>()).Returns(_olena);

        var clientRepo = Substitute.For<IClientRepository>();
        foreach (var c in clients)
            clientRepo.FindAsync(c.Id, _studio, Arg.Any<CancellationToken>()).Returns(c);

        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var r = ci.ArgAt<NotificationRequest>(0);
                sent.Add((r.Channel, r.RecipientRef, r.TemplateKey, r.CorrelationKey, r.Parameters));
                return Task.FromResult(!duplicate);
            });

        var request = new RequestNotificationHandler(
            notifications,
            ExplicitEmailOptIn.Preferences(),
            ExplicitEmailOptIn.PlatformPreferences(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        var handler = new SlotLeaderReplacedNotificationHandler(
            bookingRepo, slots, instructors, clientRepo, HostReachability.For(clients.FirstOrDefault()?.LinkedActorId, true), request,
            new StudioTime(new ConfigurationBuilder().Build()), new HostPushRequester(request, PushDevices.For(device ? clients.FirstOrDefault()?.LinkedActorId : null), TimeProvider.System, NullLogger<HostPushRequester>.Instance), NullLogger<SlotLeaderReplacedNotificationHandler>.Instance);
        return (handler, sent, bookingRepo);
    }

    private OutboxMessage Message(ScheduleSlot slot, TenantId? tenant) =>
        OutboxMessage.For(
            tenant, typeof(SlotLeaderReplaced).FullName!,
            JsonSerializer.Serialize(new SlotLeaderReplaced(tenant, slot.Id, _maria.Id, _maria.Id, _olena.Id, ChangedAt)), ChangedAt);

    [Fact]
    public async Task EachConfirmedBookingMadeBeforeTheChange_IsToldOncePerChannel_WhoLeadsInsteadOfWhom()
    {
        var slot = InHall();
        var ira = LinkedClient();
        var oleh = LinkedClient();
        var (handler, sent, _) = Build(slot, [Booked(slot, ira, ChangedAt.AddDays(-3)), Booked(slot, oleh, ChangedAt.AddDays(-2))], [ira, oleh]);

        await handler.HandleAsync(Message(slot, _studio), CancellationToken.None);

        Assert.All(sent, s => Assert.Equal("booking.leader_replaced", s.Template));
        var forIra = sent.Where(s => s.Recipient == RecipientRef.ForClient(ira.Id.Value).ToString()).ToList();
        Assert.Contains(forIra, s => s.Channel == NotificationChannel.Email);
        Assert.Equal(2, sent.Select(s => s.Recipient).Distinct().Count());
        var parameters = forIra[0].Parameters;
        Assert.Equal("Хатха", parameters["ClassName"]);
        Assert.Equal("Олена Коваль", parameters["Leader"]);
        Assert.Equal("Марія Бондар", parameters["PreviousLeader"]);
        Assert.Equal(NotificationTarget.ForEvent(slot.Id.Value), parameters[NotificationParameterKeys.TargetRoute]);
    }

    [Fact]
    public async Task ABookingMadeAfterTheChange_ACancelledOne_AndAnUnconfirmedOne_AreNotTold()
    {
        var slot = InHall();
        var after = LinkedClient();
        var cancelled = LinkedClient();
        var pending = LinkedClient();
        var (handler, sent, _) = Build(
            slot,
            [Booked(slot, after, ChangedAt.AddMinutes(5)), Booked(slot, cancelled, ChangedAt.AddDays(-2), cancel: true), Booked(slot, pending, ChangedAt.AddDays(-2), confirm: false)],
            [after, cancelled, pending]);

        await handler.HandleAsync(Message(slot, _studio), CancellationToken.None);

        Assert.Empty(sent);
    }

    [Fact]
    public async Task ARedeliveredEvent_IsNotAnError()
    {
        var slot = InHall();
        var ira = LinkedClient();
        var (handler, _, _) = Build(slot, [Booked(slot, ira, ChangedAt.AddDays(-3))], [ira], duplicate: true);

        await handler.HandleAsync(Message(slot, _studio), CancellationToken.None);
    }

    [Fact]
    public async Task AClassWithNoStudio_IsToldToNobody()
    {
        var slot = InHall();
        var ira = LinkedClient();
        var (handler, sent, bookings) = Build(slot, [Booked(slot, ira, ChangedAt.AddDays(-3))], [ira]);

        await handler.HandleAsync(Message(slot, null), CancellationToken.None);

        Assert.Empty(sent);
        await bookings.DidNotReceiveWithAnyArgs().GetBySlotAsync(default, default, default);
    }
    [Theory]
    [InlineData(3, true)]
    [InlineData(72, false)]
    public async Task AStudentWithADevice_IsPushed_OnlyWhenTheClassIsWithin24Hours_AndTheLeadersNameStaysOut(int hours, bool pushed)
    {
        var now = TimeProvider.System.GetUtcNow();
        var slot = ScheduleSlot.Create(_studio, "Хатха", new TimeRange(now.AddHours(hours), now.AddHours(hours + 1)), 10, "yoga", HallId.New());
        slot.OpenBooking();
        var ira = LinkedClient();
        var (handler, sent, _) = Build(slot, [Booked(slot, ira, ChangedAt.AddDays(-3))], [ira], device: true);

        await handler.HandleAsync(Message(slot, _studio), CancellationToken.None);

        var push = sent.Where(s => s.Channel == NotificationChannel.WebPush).ToList();
        Assert.Equal(pushed ? 1 : 0, push.Count);
        Assert.All(push, p =>
        {
            Assert.False(p.Parameters.ContainsKey("Leader"));
            Assert.False(p.Parameters.ContainsKey("PreviousLeader"));
        });
    }

}
