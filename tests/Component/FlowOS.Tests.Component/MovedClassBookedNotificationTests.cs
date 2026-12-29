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
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #7347 / DEC-385 — the people who hold a seat in a class moved after an alarm are told that it was moved (and that their booking and payment are kept), and, once the
// host chose a time, what it is. Through the real handlers and the real request handler, fed the payload exactly as the outbox stores it.
public sealed class MovedClassBookedNotificationTests
{
    private static readonly DateTimeOffset Start = new(2099, 6, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset MovedAt = new(2099, 6, 10, 12, 40, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset NewStart = new(2099, 6, 17, 12, 0, 0, TimeSpan.Zero);

    private readonly TenantId _studio = TenantId.New();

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
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: NewStart.AddDays(30), nowUtc: requestedAt);
        if (confirm)
            booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        if (cancel)
            booking.Cancel(requestedAt.AddMinutes(1), NewStart.AddDays(30), TimeSpan.Zero, "client_request");
        return booking;
    }

    private Client LinkedClient() => Client.CreateLinked(_studio, PlatformActorId.New(), $"{Guid.NewGuid():N}@example.test", "Ірина");

    // The student planned for the time the class HAD: «час уточнюється» is a matter of that time, so a class that was in 3 hours pushes and one that was in 3 days does not.
    [Theory]
    [InlineData(3, true)]
    [InlineData(72, false)]
    public async Task APendingMove_PushesAStudentWithADevice_OnlyWhenTheTimeTheClassHadIsWithin24Hours(int hours, bool pushed)
    {
        var now = TimeProvider.System.GetUtcNow();
        var slot = ScheduleSlot.Create(_studio, "Хатха", new TimeRange(now.AddHours(hours), now.AddHours(hours + 1)), 10, "yoga", HallId.New());
        slot.OpenBooking();
        var ira = LinkedClient();
        var (notifier, sent) = Build(slot, [Booked(slot, ira, MovedAt.AddDays(-3))], [ira], device: true);
        var message = OutboxMessage.For(
            slot.TenantId, typeof(ClassMovedPending).FullName!,
            JsonSerializer.Serialize(new ClassMovedPending(slot.TenantId, slot.Id, MovedAt, now.AddHours(hours))), MovedAt);

        await new ClassMovedPendingNotificationHandler(notifier).HandleAsync(message, CancellationToken.None);

        Assert.Equal(pushed ? 1 : 0, sent.Count(s => s.Channel == NotificationChannel.WebPush));
    }

    // #13694 — a child has no account: the move of their class is told to the owner of the family membership, naming the child.
    [Fact]
    public async Task AChildsMovedClass_IsToldToTheOwner_WithTheChildNamed()
    {
        var slot = InHall();
        var owner = LinkedClient();
        var child = Client.Create(_studio, "Марко", "Коваль", gdprConsentGiven: true);
        var (notifier, sent) = Build(
            slot, [Booked(slot, child, MovedAt.AddDays(-3))], [child, owner], person: owner.LinkedActorId, memberships: FamilyMemberships.Of(_studio, owner, child));

        await new ClassMovedPendingNotificationHandler(notifier).HandleAsync(Moved(slot), CancellationToken.None);

        Assert.NotEmpty(sent);
        Assert.All(sent, s => Assert.Equal(RecipientRef.ForClient(owner.Id.Value).ToString(), s.Recipient));
        Assert.All(sent, s => Assert.Equal("Хатха · Марко", s.Parameters["ClassName"]));
    }

    private sealed record Sent(TenantId? Tenant, NotificationChannel Channel, string Recipient, string Template, string Correlation, IReadOnlyDictionary<string, string> Parameters);

    private (ClassMoveBookedNotifier Notifier, List<Sent> Sent) Build(
        ScheduleSlot slot, IReadOnlyList<BookingAggregate> bookings, IReadOnlyList<Client> clients, bool duplicate = false, PlatformActorId? person = null, bool device = false,
        FlowOS.Modules.Memberships.Application.Queries.IMembershipRepository? memberships = null)
    {
        var sent = new List<Sent>();

        var bookingRepo = Substitute.For<IBookingRepository>();
        bookingRepo.GetBySlotAsync(_studio, Arg.Any<BookingSlotId>(), Arg.Any<CancellationToken>()).Returns(bookings);
        bookingRepo.GetBySlotIdsAsync(Arg.Any<IReadOnlyCollection<BookingSlotId>>(), Arg.Any<CancellationToken>()).Returns(bookings);

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);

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
                sent.Add(new Sent(r.TenantIdOrNull, r.Channel, r.RecipientRef, r.TemplateKey, r.CorrelationKey, r.Parameters));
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

        var notifier = new ClassMoveBookedNotifier(
            bookingRepo, slots, clientRepo, HostReachability.For(person ?? clients.FirstOrDefault()?.LinkedActorId, true), request,
            new StudioTime(new ConfigurationBuilder().Build()), new HostPushRequester(request, PushDevices.For(device ? clients.FirstOrDefault()?.LinkedActorId : null), TimeProvider.System, NullLogger<HostPushRequester>.Instance), NullLogger<ClassMoveBookedNotifier>.Instance,
            family: memberships is null ? null : new FamilyAddressee(memberships, clientRepo, bookingRepo));
        return (notifier, sent);
    }

    private static OutboxMessage Moved(ScheduleSlot slot) =>
        OutboxMessage.For(
            slot.TenantId, typeof(ClassMovedPending).FullName!, JsonSerializer.Serialize(new ClassMovedPending(slot.TenantId, slot.Id, MovedAt, Start)), MovedAt);

    private static OutboxMessage Chosen(ScheduleSlot slot) =>
        OutboxMessage.For(
            slot.TenantId, typeof(ClassNewTimeChosen).FullName!,
            JsonSerializer.Serialize(new ClassNewTimeChosen(slot.TenantId, slot.Id, MovedAt.AddDays(1), Start, NewStart, NewStart.AddHours(1))), MovedAt.AddDays(1));

    [Fact]
    public async Task AMovedClass_TellsEachConfirmedBookingMadeBeforeTheMove_TheTimeItHad_AndTheRouteToTheClass()
    {
        var slot = InHall();
        var ira = LinkedClient();
        var oleh = LinkedClient();
        var (notifier, sent) = Build(slot, [Booked(slot, ira, MovedAt.AddDays(-3)), Booked(slot, oleh, MovedAt.AddDays(-2))], [ira, oleh]);

        await new ClassMovedPendingNotificationHandler(notifier).HandleAsync(Moved(slot), CancellationToken.None);

        Assert.All(sent, s => Assert.Equal("booking.class_moved_pending", s.Template));
        Assert.Equal(2, sent.Select(s => s.Recipient).Distinct().Count());
        var forIra = sent.Where(s => s.Recipient == RecipientRef.ForClient(ira.Id.Value).ToString()).ToList();
        Assert.Contains(forIra, s => s.Channel == NotificationChannel.Email);
        Assert.Contains(forIra, s => s.Channel == NotificationChannel.InApp);
        Assert.Equal("Хатха", forIra[0].Parameters["ClassName"]);
        Assert.Contains("10", forIra[0].Parameters["When"]);
        Assert.Equal(NotificationTarget.ForEvent(slot.Id.Value), forIra[0].Parameters[NotificationParameterKeys.TargetRoute]);
    }

    [Fact]
    public async Task AMovedClass_DoesNotTellABookingMadeAfterTheMove_ACancelledOne_OrAnUnconfirmedOne()
    {
        var slot = InHall();
        var after = LinkedClient();
        var cancelled = LinkedClient();
        var pending = LinkedClient();
        var (notifier, sent) = Build(
            slot,
            [Booked(slot, after, MovedAt.AddMinutes(5)), Booked(slot, cancelled, MovedAt.AddDays(-3), cancel: true), Booked(slot, pending, MovedAt.AddDays(-3), confirm: false)],
            [after, cancelled, pending]);

        await new ClassMovedPendingNotificationHandler(notifier).HandleAsync(Moved(slot), CancellationToken.None);

        Assert.Empty(sent);
    }

    [Fact]
    public async Task TheNewTime_TellsEveryConfirmedBooking_TheNewTime()
    {
        var slot = InHall();
        var ira = LinkedClient();
        var (notifier, sent) = Build(slot, [Booked(slot, ira, MovedAt.AddDays(-3))], [ira]);

        await new ClassNewTimeChosenNotificationHandler(notifier).HandleAsync(Chosen(slot), CancellationToken.None);

        Assert.All(sent, s => Assert.Equal("booking.class_new_time", s.Template));
        Assert.Contains(sent, s => s.Channel == NotificationChannel.Email);
        Assert.Contains("17", sent[0].Parameters["When"]);
    }

    [Fact]
    public async Task ARedelivery_IsRefusedAsADuplicate_AndIsNotAnError()
    {
        var slot = InHall();
        var ira = LinkedClient();
        var (notifier, _) = Build(slot, [Booked(slot, ira, MovedAt.AddDays(-3))], [ira], duplicate: true);

        await new ClassMovedPendingNotificationHandler(notifier).HandleAsync(Moved(slot), CancellationToken.None);
    }

    [Fact]
    public async Task TheCorrelationKeyCarriesTheMoment_SoAClassMovedTwiceTellsItsPeopleTwice()
    {
        var slot = InHall();
        var ira = LinkedClient();
        var booking = Booked(slot, ira, MovedAt.AddDays(-3));
        var (notifier, sent) = Build(slot, [booking], [ira]);
        var handler = new ClassMovedPendingNotificationHandler(notifier);

        await handler.HandleAsync(Moved(slot), CancellationToken.None);
        await handler.HandleAsync(
            OutboxMessage.For(slot.TenantId, typeof(ClassMovedPending).FullName!, JsonSerializer.Serialize(new ClassMovedPending(slot.TenantId, slot.Id, MovedAt.AddDays(8), Start)), MovedAt.AddDays(8)),
            CancellationToken.None);

        Assert.Equal(2, sent.Select(s => s.Correlation).Distinct().Count());
    }

    [Fact]
    public async Task AClassWithNoStudio_TellsItsPeople_ByActor_WithNoTenant()
    {
        var teacher = PlatformActorId.New();
        var slot = ScheduleSlot.Create(null, "Практика", new TimeRange(Start, Start.AddHours(1)), 10, "yoga", null, ownedBy: SlotOwner.Practitioner(teacher), location: "вул. Хрещатик 1");
        slot.OpenBooking();
        var guest = PlatformActorId.New();
        var booking = BookingAggregate.CreateForVenuelessEvent(guest, new BookingSlotId(slot.Id.Value), false, true, Start, MovedAt.AddDays(-3));
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        var (notifier, sent) = Build(slot, [booking], [], person: guest);

        await new ClassMovedPendingNotificationHandler(notifier).HandleAsync(Moved(slot), CancellationToken.None);

        Assert.NotEmpty(sent);
        Assert.All(sent, s =>
        {
            Assert.Null(s.Tenant);
            Assert.Equal(RecipientRef.ForActor(guest.Value).ToString(), s.Recipient);
        });
    }
}
